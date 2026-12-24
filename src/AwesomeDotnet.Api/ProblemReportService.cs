using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace AwesomeDotnet.Api;

public sealed class ProblemReportService
{
    private readonly SubmissionSettings _settings;
    private readonly IProblemReportStore _reports;
    private readonly ICatalogEditApiStore _edits;
    private readonly CatalogLookup _catalog;
    private readonly DeterministicChecker _checker;

    public ProblemReportService(
        SubmissionSettings settings,
        IProblemReportStore reports,
        ICatalogEditApiStore edits,
        CatalogLookup catalog,
        DeterministicChecker checker)
    {
        _settings = settings;
        _reports = reports;
        _edits = edits;
        _catalog = catalog;
        _checker = checker;
    }

    public async Task<(int Status, object Body)> CreateAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to report a problem." });
        }

        if (_settings.IsDeniedSubmitter(principal.Login))
        {
            return (StatusCodes.Status403Forbidden, new ApiError { Error = "This GitHub account is not allowed to submit reports." });
        }

        CreateProblemReportRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(
                request.Body,
                ApiJsonContext.Default.CreateProblemReportRequest,
                cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        var validation = Validate(payload);
        if (validation.Count > 0)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Report is invalid.", Reasons = validation });
        }

        var project = _catalog.FindById(payload!.ProjectId!.Trim());
        if (project is null || string.IsNullOrWhiteSpace(project.Id) || string.IsNullOrWhiteSpace(project.Name))
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "That catalog project was not found." });
        }

        var account = await _checker.GetGitHubAccountCreatedAtAsync(principal.Login, cancellationToken);
        if (account.TransientReason is not null)
        {
            return (StatusCodes.Status503ServiceUnavailable, new ApiError
            {
                Error = "Could not verify the GitHub account age right now. Try again later.",
                Reasons = [account.TransientReason]
            });
        }

        if (!account.Ok || account.CreatedAt is null)
        {
            return (StatusCodes.Status403Forbidden, new ApiError { Error = "Could not read the signed-in GitHub account." });
        }

        var ageDays = (DateTimeOffset.UtcNow - account.CreatedAt.Value).TotalDays;
        if (ageDays < _settings.MinAccountAgeDays)
        {
            return (StatusCodes.Status403Forbidden, new ApiError
            {
                Error = $"GitHub accounts must be at least {_settings.MinAccountAgeDays} days old to submit a report."
            });
        }

        var existing = await _reports.ListAllAsync(cancellationToken);
        var mine = existing.Where(item => item.ReporterId == principal.UserId).ToList();
        if (mine.Any(item =>
                item.State == ProblemReportStates.Open &&
                item.ProjectId.Equals(project.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "You already have an open report for this project."
            });
        }

        var openCount = mine.Count(item => item.State == ProblemReportStates.Open);
        if (openCount >= _settings.ReportMaxOpen)
        {
            return (StatusCodes.Status429TooManyRequests, new ApiError
            {
                Error = $"You already have {_settings.ReportMaxOpen} open reports."
            });
        }

        var monthAgo = DateTimeOffset.UtcNow.AddDays(-30);
        var monthlyCount = mine.Count(item =>
            DateTimeOffset.TryParse(item.CreatedAt, out var created) && created >= monthAgo);
        if (monthlyCount >= _settings.ReportMaxPerMonth)
        {
            return (StatusCodes.Status429TooManyRequests, new ApiError
            {
                Error = $"You can submit at most {_settings.ReportMaxPerMonth} reports in 30 days."
            });
        }

        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var record = new ProblemReportRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            ProjectId = project.Id,
            ProjectName = project.Name,
            ProjectUrl = project.Url,
            ReporterId = principal.UserId,
            ReporterLogin = principal.Login,
            Reason = payload.Reason!.Trim(),
            Note = EmptyToNull(payload.Note),
            State = ProblemReportStates.Open,
            CreatedAt = now,
            UpdatedAt = now
        };
        record.Audit.Add(new ReportAuditRecord
        {
            Who = principal.Login,
            When = now,
            FromState = null,
            ToState = ProblemReportStates.Open,
            Reason = "Report stored."
        });

        await _reports.SaveAsync(record, etag: null, cancellationToken);
        return (StatusCodes.Status201Created, record);
    }

    public async Task<(int Status, object Body)> ListOpenAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var items = (await _reports.ListAllAsync(cancellationToken))
            .Where(item => item.State == ProblemReportStates.Open)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new ProblemReportQueueItem
            {
                Id = item.Id,
                ProjectId = item.ProjectId,
                ProjectName = item.ProjectName,
                ProjectUrl = item.ProjectUrl,
                Reason = item.Reason,
                ReasonLabel = ProblemReportReasons.Label(item.Reason),
                Note = item.Note,
                ReporterLogin = item.ReporterLogin,
                State = item.State,
                CreatedAt = item.CreatedAt
            })
            .ToList();
        return (StatusCodes.Status200OK, items);
    }

    public async Task<(int Status, object Body)> GetAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var stored = await _reports.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Report was not found." });
        }

        return (StatusCodes.Status200OK, new ProblemReportDetail
        {
            Report = stored.Record,
            Project = await BuildProjectDetailAsync(stored.Record.ProjectId, cancellationToken),
            Audit = stored.Record.Audit
        });
    }

    public async Task<(int Status, object Body)> DismissAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var stored = await _reports.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Report was not found." });
        }

        if (stored.Record.State != ProblemReportStates.Open)
        {
            return (StatusCodes.Status409Conflict, new ApiError { Error = "This report is not open." });
        }

        var record = stored.Record;
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.State = ProblemReportStates.Dismissed;
        record.UpdatedAt = now;
        record.DismissedAt = now;
        record.DismissedBy = reviewer.User!.Login;
        record.Audit.Add(new ReportAuditRecord
        {
            Who = reviewer.User.Login,
            When = now,
            FromState = ProblemReportStates.Open,
            ToState = ProblemReportStates.Dismissed,
            Reason = "Reviewer dismissed the report. The catalog listing was not changed."
        });

        try
        {
            await _reports.SaveAsync(record, stored.ETag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The report changed while it was being saved. Reload and try again."
            });
        }

        return (StatusCodes.Status200OK, new ProblemReportDetail
        {
            Report = record,
            Project = await BuildProjectDetailAsync(record.ProjectId, cancellationToken),
            Audit = record.Audit
        });
    }

    public async Task<(int Status, object Body)> GetCatalogEntryAsync(
        HttpRequest request,
        string projectId,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var detail = await BuildProjectDetailAsync(projectId, cancellationToken);
        if (detail is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "That catalog project was not found." });
        }

        return (StatusCodes.Status200OK, detail);
    }

    public async Task<(int Status, object Body)> SaveCatalogEditAsync(
        HttpRequest request,
        string projectId,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var project = _catalog.FindById(projectId);
        if (project is null || string.IsNullOrWhiteSpace(project.Id))
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "That catalog project was not found." });
        }

        SaveCatalogEditRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(
                request.Body,
                ApiJsonContext.Default.SaveCatalogEditRequest,
                cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        var validation = ValidateEdit(payload);
        if (validation.Count > 0)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Catalog edit is invalid.", Reasons = validation });
        }

        var published = SnapshotFromProject(project);
        var stored = await _edits.GetByProjectIdAsync(project.Id, cancellationToken);
        var current = stored?.Record is { Status: CatalogEditStatuses.Pending }
            ? SnapshotFromEdit(stored.Record, published.Tags)
            : published;

        if (!CommercialTags.TryNormalize(payload!.Tags, out var selectedTags, out var tagError))
        {
            return (StatusCodes.Status400BadRequest, new ApiError
            {
                Error = "Catalog edit is invalid.",
                Reasons = [tagError ?? "Tags are invalid."]
            });
        }

        var next = new CatalogEditSnapshot
        {
            Name = payload.Name!.Trim(),
            Description = payload.Description!.Trim(),
            CategoryIds = payload.CategoryIds!.Select(id => id.Trim()).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal).ToList(),
            Tags = payload.Tags is null ? [.. current.Tags] : selectedTags,
            Url = payload.Url!.Trim(),
            ListingStatus = payload.ListingStatus!.Trim(),
            Delete = payload.Delete
        };

        var changes = Diff(current, next);
        if (changes.Count == 0)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "The catalog edit does not change any fields." });
        }

        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        CatalogEditRecord record;
        string? etag;
        if (stored?.Record is { Status: CatalogEditStatuses.Pending })
        {
            record = stored.Record;
            etag = stored.ETag;
            record.Name = next.Name;
            record.Description = next.Description;
            record.CategoryIds = next.CategoryIds;
            record.Tags = next.Tags;
            record.Url = next.Url;
            record.ListingStatus = next.ListingStatus;
            record.Delete = next.Delete;
            record.EditedBy = reviewer.User!.Login;
            record.UpdatedAt = now;
        }
        else
        {
            record = new CatalogEditRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                ProjectId = project.Id,
                Status = CatalogEditStatuses.Pending,
                Name = next.Name,
                Description = next.Description,
                CategoryIds = next.CategoryIds,
                Tags = next.Tags,
                Url = next.Url,
                ListingStatus = next.ListingStatus,
                Delete = next.Delete,
                Previous = published,
                EditedBy = reviewer.User!.Login,
                CreatedAt = now,
                UpdatedAt = now
            };
            etag = stored?.ETag;
        }

        record.Audit ??= [];
        record.Audit.Add(new CatalogEditAuditRecord
        {
            Who = reviewer.User.Login,
            When = now,
            Reason = next.Delete
                ? current.Delete
                    ? "Reviewer saved a pending catalog edit. The entry remains marked for deletion on the next publish run."
                    : "Reviewer marked the catalog entry for deletion. The weekly publish job will remove it from the catalog."
                : current.Delete
                    ? "Reviewer cleared the pending deletion mark. The listing changes on the next publish run."
                    : "Reviewer saved a pending catalog edit. The listing changes on the next publish run.",
            Changes = changes
        });

        try
        {
            await _edits.SaveAsync(record, etag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The catalog edit changed while it was being saved. Reload and try again."
            });
        }
        catch (IOException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The catalog edit changed while it was being saved. Reload and try again."
            });
        }

        await DismissOriginatingReportAsync(
            payload.ReportId,
            project.Id,
            reviewer.User!.Login,
            next.Delete,
            cancellationToken);

        var detail = await BuildProjectDetailAsync(project.Id, cancellationToken);
        if (detail is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "That catalog project was not found." });
        }

        return (StatusCodes.Status200OK, detail);
    }

    private async Task DismissOriginatingReportAsync(
        string? reportId,
        string projectId,
        string reviewerLogin,
        bool deleted,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reportId))
        {
            return;
        }

        var stored = await _reports.GetAsync(reportId.Trim(), cancellationToken);
        if (stored is null ||
            stored.Record.State != ProblemReportStates.Open ||
            !stored.Record.ProjectId.Equals(projectId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var record = stored.Record;
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.State = ProblemReportStates.Dismissed;
        record.UpdatedAt = now;
        record.DismissedAt = now;
        record.DismissedBy = reviewerLogin;
        record.Audit.Add(new ReportAuditRecord
        {
            Who = reviewerLogin,
            When = now,
            FromState = ProblemReportStates.Open,
            ToState = ProblemReportStates.Dismissed,
            Reason = deleted
                ? "Reviewer saved a pending catalog deletion. The report was dismissed."
                : "Reviewer saved a catalog edit. The report was dismissed."
        });

        try
        {
            await _reports.SaveAsync(record, stored.ETag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            // The catalog edit is already stored. Leave the report open if it changed.
        }
    }

    private async Task<CatalogEditDetail?> BuildProjectDetailAsync(string projectId, CancellationToken cancellationToken)
    {
        var project = _catalog.FindById(projectId);
        if (project is null || string.IsNullOrWhiteSpace(project.Id))
        {
            return null;
        }

        var published = SnapshotFromProject(project);
        var stored = await _edits.GetByProjectIdAsync(project.Id, cancellationToken);
        var pending = stored?.Record is { Status: CatalogEditStatuses.Pending } ? stored.Record : null;
        var current = pending is null ? published : SnapshotFromEdit(pending, published.Tags);
        return new CatalogEditDetail
        {
            ProjectId = project.Id,
            Name = current.Name,
            Description = current.Description,
            CategoryIds = current.CategoryIds,
            Tags = current.Tags,
            Url = current.Url,
            ListingStatus = current.ListingStatus,
            Delete = current.Delete,
            PublishedName = published.Name,
            PublishedDescription = published.Description,
            PublishedCategoryIds = published.CategoryIds,
            PublishedTags = published.Tags,
            PublishedUrl = published.Url,
            PublishedListingStatus = published.ListingStatus,
            PendingEdit = pending
        };
    }

    private List<string> Validate(CreateProblemReportRequest? payload)
    {
        var reasons = new List<string>();
        if (payload is null)
        {
            reasons.Add("Request body is required.");
            return reasons;
        }

        if (string.IsNullOrWhiteSpace(payload.ProjectId) || payload.ProjectId.Trim().Length > FieldLimits.Title)
        {
            reasons.Add("A catalog project id is required.");
        }

        if (string.IsNullOrWhiteSpace(payload.Reason) || !ProblemReportReasons.All.Contains(payload.Reason.Trim()))
        {
            reasons.Add("Choose one report reason.");
        }

        if (!string.IsNullOrWhiteSpace(payload.Note) && payload.Note.Trim().Length > FieldLimits.ReportNote)
        {
            reasons.Add($"Note must be at most {FieldLimits.ReportNote} characters.");
        }

        return reasons;
    }

    private List<string> ValidateEdit(SaveCatalogEditRequest? payload)
    {
        var reasons = new List<string>();
        if (payload is null)
        {
            reasons.Add("Request body is required.");
            return reasons;
        }

        if (string.IsNullOrWhiteSpace(payload.Name))
        {
            reasons.Add("A name is required.");
        }
        else if (payload.Name.Trim().Length > FieldLimits.Title)
        {
            reasons.Add($"Name must be at most {FieldLimits.Title} characters.");
        }

        if (string.IsNullOrWhiteSpace(payload.Description))
        {
            reasons.Add("A description is required.");
        }
        else if (payload.Description.Trim().Length > FieldLimits.Description)
        {
            reasons.Add($"Description must be at most {FieldLimits.Description} characters.");
        }

        var categoryIds = payload.CategoryIds?.Select(id => id.Trim()).Where(id => id.Length > 0).ToList() ?? [];
        if (categoryIds.Count == 0)
        {
            reasons.Add("Choose at least one category from the existing catalog.");
        }
        else if (categoryIds.Count > FieldLimits.MaxCategories)
        {
            reasons.Add($"Choose at most {FieldLimits.MaxCategories} categories.");
        }
        else if (categoryIds.Any(id => id.Length > FieldLimits.CategoryId || !_catalog.CategoryExists(id)))
        {
            reasons.Add("Choose categories from the existing catalog.");
        }

        if (!UrlNormalizer.TryParseHttpsUrl(payload.Url, out _, out var urlError))
        {
            reasons.Add("URL: " + urlError);
        }
        else if (_settings.IsDeniedUrl(payload.Url))
        {
            reasons.Add("This project URL is not allowed.");
        }

        if (string.IsNullOrWhiteSpace(payload.ListingStatus) || !ListingStatuses.All.Contains(payload.ListingStatus.Trim()))
        {
            reasons.Add("Listing status must be listed, archived, or dead.");
        }

        return reasons;
    }

    private (SignedInUser? User, (int Status, object Body)? Error) RequireReviewer(HttpRequest request)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (null, (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to review reports." }));
        }

        if (!_settings.IsReviewer(principal.Login))
        {
            return (null, (StatusCodes.Status403Forbidden, new ApiError { Error = "Reviewer access is required." }));
        }

        return (principal, null);
    }

    private static CatalogEditSnapshot SnapshotFromProject(CatalogProject project) => new()
    {
        Name = project.Name ?? "",
        Description = project.Description ?? "",
        CategoryIds = [.. project.CategoryIds],
        Tags = [.. project.Tags],
        Url = project.Url ?? "",
        ListingStatus = string.IsNullOrWhiteSpace(project.Status) ? ListingStatuses.Listed : project.Status,
        Delete = false
    };

    private static CatalogEditSnapshot SnapshotFromEdit(CatalogEditRecord edit, IReadOnlyList<string> publishedTags) => new()
    {
        Name = edit.Name,
        Description = edit.Description,
        CategoryIds = [.. edit.CategoryIds],
        Tags = edit.Tags is null ? [.. publishedTags] : [.. edit.Tags],
        Url = edit.Url,
        ListingStatus = edit.ListingStatus,
        Delete = edit.Delete
    };

    private static List<CatalogEditChange> Diff(CatalogEditSnapshot from, CatalogEditSnapshot to)
    {
        var changes = new List<CatalogEditChange>();
        AddChange(changes, "name", from.Name, to.Name);
        AddChange(changes, "description", from.Description, to.Description);
        AddChange(changes, "url", from.Url, to.Url);
        AddChange(changes, "listingStatus", from.ListingStatus, to.ListingStatus);
        var fromCategories = string.Join(",", from.CategoryIds);
        var toCategories = string.Join(",", to.CategoryIds);
        AddChange(changes, "categoryIds", fromCategories, toCategories);
        AddChange(changes, "tags", string.Join(",", from.Tags), string.Join(",", to.Tags));
        AddChange(changes, "delete", from.Delete ? "true" : "false", to.Delete ? "true" : "false");
        return changes;
    }

    private static void AddChange(List<CatalogEditChange> changes, string field, string? from, string? to)
    {
        if (!string.Equals(from, to, StringComparison.Ordinal))
        {
            changes.Add(new CatalogEditChange { Field = field, From = from, To = to });
        }
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
