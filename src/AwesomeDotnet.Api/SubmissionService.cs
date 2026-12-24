using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace AwesomeDotnet.Api;

public sealed class SubmissionService
{
    private readonly SubmissionSettings _settings;
    private readonly ISubmissionStore _store;
    private readonly CatalogLookup _catalog;
    private readonly DeterministicChecker _checker;
    private readonly AiReviewer _aiReviewer;

    public SubmissionService(
        SubmissionSettings settings,
        ISubmissionStore store,
        CatalogLookup catalog,
        DeterministicChecker checker,
        AiReviewer aiReviewer)
    {
        _settings = settings;
        _store = store;
        _catalog = catalog;
        _checker = checker;
        _aiReviewer = aiReviewer;
    }

    public async Task<(int Status, object Body)> CreateAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to submit a project." });
        }

        CreateSubmissionRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(request.Body, ApiJsonContext.Default.CreateSubmissionRequest, cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        var validation = Validate(payload);
        if (validation.Count > 0)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Submission is invalid.", Reasons = validation });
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
                Error = $"GitHub accounts must be at least {_settings.MinAccountAgeDays} days old to submit."
            });
        }

        var existing = await _store.ListAllAsync(cancellationToken);
        var mine = existing.Where(item => item.SubmitterId == principal.UserId).ToList();
        var openCount = mine.Count(item => item.State is SubmissionStates.Received or SubmissionStates.Pending);
        if (openCount >= _settings.MaxOpen)
        {
            return (StatusCodes.Status429TooManyRequests, new ApiError
            {
                Error = $"You already have {_settings.MaxOpen} open submissions."
            });
        }

        var monthAgo = DateTimeOffset.UtcNow.AddDays(-30);
        var monthlyCount = mine.Count(item =>
            DateTimeOffset.TryParse(item.CreatedAt, out var created) && created >= monthAgo);
        if (monthlyCount >= _settings.MaxPerMonth)
        {
            return (StatusCodes.Status429TooManyRequests, new ApiError
            {
                Error = $"You can submit at most {_settings.MaxPerMonth} projects in 30 days."
            });
        }

        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var record = new SubmissionRecord
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = "new",
            SubmitterId = principal.UserId,
            SubmitterLogin = principal.Login,
            ProjectUrl = EmptyToNull(payload!.ProjectUrl),
            NugetUrl = EmptyToNull(payload.NugetUrl),
            NormalizedRepo = string.IsNullOrWhiteSpace(payload.ProjectUrl) ? null : UrlNormalizer.NormalizeRepo(payload.ProjectUrl),
            NugetPackageId = string.IsNullOrWhiteSpace(payload.NugetUrl) ? null : UrlNormalizer.TryParseNugetPackageId(payload.NugetUrl),
            ProposedTitle = payload.Title!.Trim(),
            ProposedDescription = payload.Description!.Trim(),
            ProposedCategoryId = payload.ProposedCategoryId!.Trim(),
            Rationale = payload.Rationale!.Trim(),
            State = SubmissionStates.Received,
            CreatedAt = now,
            UpdatedAt = now
        };

        await _store.SaveAsync(record, etag: null, cancellationToken);
        var stored = await RunChecksAndSaveAsync(record.Id, cancellationToken);
        return (StatusCodes.Status201Created, (stored ?? record).ToPublic());
    }

    public async Task<(int Status, object Body)> ListMineAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to view submissions." });
        }

        var all = await _store.ListAllAsync(cancellationToken);
        var mine = all
            .Where(item => item.SubmitterId == principal.UserId)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => item.ToPublic())
            .ToList();
        return (StatusCodes.Status200OK, mine);
    }

    public async Task<(int Status, object Body)> GetMineAsync(HttpRequest request, string id, CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to view submissions." });
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null || stored.Record.SubmitterId != principal.UserId)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        return (StatusCodes.Status200OK, stored.Record.ToPublic());
    }

    public async Task<(int Status, object Body)> RunChecksAsync(HttpRequest request, string id, CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to run checks." });
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null || stored.Record.SubmitterId != principal.UserId)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        if (stored.Record.State != SubmissionStates.Received)
        {
            return (StatusCodes.Status200OK, stored.Record.ToPublic());
        }

        var updated = await RunChecksAndSaveAsync(id, cancellationToken);
        return (StatusCodes.Status200OK, (updated ?? stored.Record).ToPublic());
    }

    public async Task<(int Status, object Body)> RunAiReviewAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to continue review." });
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        var isOwner = stored.Record.SubmitterId == principal.UserId;
        var isReviewer = _settings.IsReviewer(principal.Login);
        if (!isOwner && !isReviewer)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        if (stored.Record.State == SubmissionStates.RejectedAuto)
        {
            return (StatusCodes.Status200OK, stored.Record.ToPublic());
        }

        if (stored.Record.State is not (SubmissionStates.Pending or SubmissionStates.Accepted))
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "Deterministic checks must finish before AI review can run."
            });
        }

        if (isOwner && !isReviewer && !stored.Record.NeedsAiReviewRetry() && stored.Record.AiReview is not null)
        {
            return (StatusCodes.Status200OK, stored.Record.ToPublic());
        }

        var updated = await RunAiReviewAndSaveAsync(id, cancellationToken);
        var result = updated ?? stored.Record;
        return (StatusCodes.Status200OK, result.ToPublic());
    }

    public async Task<(int Status, object Body)> ListForReviewAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var principal = RequireReviewer(request);
        if (principal.Error is not null)
        {
            return principal.Error.Value;
        }

        var all = await _store.ListAllAsync(cancellationToken);
        var items = all
            .OrderByDescending(item => item.CreatedAt)
            .ToList();
        return (StatusCodes.Status200OK, items);
    }

    public async Task<(int Status, object Body)> GetForReviewAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var principal = RequireReviewer(request);
        if (principal.Error is not null)
        {
            return principal.Error.Value;
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        return (StatusCodes.Status200OK, stored.Record);
    }

    public object Limits() => new
    {
        maxOpen = _settings.MaxOpen,
        maxPerMonth = _settings.MaxPerMonth,
        minAccountAgeDays = _settings.MinAccountAgeDays,
        fieldLimits = new
        {
            url = FieldLimits.Url,
            title = FieldLimits.Title,
            description = FieldLimits.Description,
            rationale = FieldLimits.Rationale
        }
    };

    private async Task<SubmissionRecord?> RunChecksAndSaveAsync(string id, CancellationToken requestAborted)
    {
        var stored = await _store.GetAsync(id, requestAborted);
        if (stored is null)
        {
            return null;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        budget.CancelAfter(TimeSpan.FromSeconds(_settings.CheckBudgetSeconds));

        CheckRunResult result;
        try
        {
            result = await _checker.RunAsync(stored.Record, budget.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException)
        {
            result = new CheckRunResult
            {
                Completed = false,
                IncompleteReason = "Deterministic checks did not finish in time or an upstream call failed."
            };
        }

        var record = stored.Record;
        record.UpdatedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.NormalizedRepo = result.NormalizedRepo ?? record.NormalizedRepo;
        record.NugetPackageId = result.NugetPackageId ?? record.NugetPackageId;

        if (!result.Completed)
        {
            record.State = SubmissionStates.Received;
            record.Checks = result.Checks;
            record.ChecksIncompleteReason = result.IncompleteReason;
            record.RejectionReasons = [];
        }
        else
        {
            record.Checks = result.Checks;
            record.CheckedAt = record.UpdatedAt;
            record.ChecksIncompleteReason = null;
            var failures = result.Checks
                .Where(check => check.Outcome == CheckOutcomes.Fail)
                .Select(check => check.Reason)
                .Distinct()
                .ToList();
            if (failures.Count > 0)
            {
                record.State = SubmissionStates.RejectedAuto;
                record.RejectionReasons = failures;
            }
            else
            {
                record.State = SubmissionStates.Pending;
                record.RejectionReasons = [];
            }
        }

        try
        {
            await _store.SaveAsync(record, stored.ETag, requestAborted);
        }
        catch (Exception)
        {
            var latest = await _store.GetAsync(id, requestAborted);
            return latest?.Record ?? record;
        }

        return record;
    }

    private async Task<SubmissionRecord?> RunAiReviewAndSaveAsync(string id, CancellationToken requestAborted)
    {
        var stored = await _store.GetAsync(id, requestAborted);
        if (stored is null)
        {
            return null;
        }

        using var budget = CancellationTokenSource.CreateLinkedTokenSource(requestAborted);
        budget.CancelAfter(TimeSpan.FromSeconds(_settings.AiReviewBudgetSeconds));

        var record = stored.Record;
        try
        {
            await _aiReviewer.ApplyAsync(record, budget.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException)
        {
            record.UpdatedAt = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            record.State = SubmissionStates.Pending;
            record.AiReview = new AiReviewRecord
            {
                Status = AiReviewStatuses.Failed,
                IncompleteReason = "AI review did not finish in time or an upstream call failed.",
                ReviewedAt = record.UpdatedAt
            };
            record.Routing = new RoutingDecision
            {
                Outcome = RoutingOutcomes.HumanReview,
                Reason = "AI review did not finish, so a person must review.",
                ShadowMode = _settings.AiReviewShadowMode,
                DecidedAt = record.UpdatedAt
            };
        }

        try
        {
            await _store.SaveAsync(record, stored.ETag, requestAborted);
        }
        catch (Exception)
        {
            var latest = await _store.GetAsync(id, requestAborted);
            return latest?.Record ?? record;
        }

        return record;
    }

    private (SignedInUser? User, (int Status, object Body)? Error) RequireReviewer(HttpRequest request)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (null, (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to review submissions." }));
        }

        if (!_settings.IsReviewer(principal.Login))
        {
            return (null, (StatusCodes.Status403Forbidden, new ApiError { Error = "Reviewer access is required." }));
        }

        return (principal, null);
    }

    private List<string> Validate(CreateSubmissionRequest? payload)
    {
        var reasons = new List<string>();
        if (payload is null)
        {
            reasons.Add("Request body is required.");
            return reasons;
        }

        var projectUrl = EmptyToNull(payload.ProjectUrl);
        var nugetUrl = EmptyToNull(payload.NugetUrl);
        if (projectUrl is null && nugetUrl is null)
        {
            reasons.Add("Provide a project URL, a NuGet URL, or both.");
        }

        if (projectUrl is not null && !UrlNormalizer.TryParseHttpsUrl(projectUrl, out _, out var projectError))
        {
            reasons.Add("Project URL: " + projectError);
        }

        if (nugetUrl is not null)
        {
            if (!UrlNormalizer.TryParseHttpsUrl(nugetUrl, out _, out var nugetError))
            {
                reasons.Add("NuGet URL: " + nugetError);
            }
            else if (UrlNormalizer.TryParseNugetPackageId(nugetUrl) is null)
            {
                reasons.Add("NuGet URL must be an https nuget.org package URL.");
            }
        }

        if (string.IsNullOrWhiteSpace(payload.Title))
        {
            reasons.Add("A title or package name is required.");
        }
        else if (payload.Title.Trim().Length > FieldLimits.Title)
        {
            reasons.Add($"Title must be at most {FieldLimits.Title} characters.");
        }

        if (string.IsNullOrWhiteSpace(payload.ProposedCategoryId) ||
            payload.ProposedCategoryId.Trim().Length > FieldLimits.CategoryId ||
            !_catalog.CategoryExists(payload.ProposedCategoryId.Trim()))
        {
            reasons.Add("Choose a category from the existing catalog.");
        }

        if (string.IsNullOrWhiteSpace(payload.Description))
        {
            reasons.Add("A short description is required.");
        }
        else if (payload.Description.Trim().Length > FieldLimits.Description)
        {
            reasons.Add($"Description must be at most {FieldLimits.Description} characters.");
        }

        if (string.IsNullOrWhiteSpace(payload.Rationale))
        {
            reasons.Add("A rationale is required.");
        }
        else if (payload.Rationale.Trim().Length > FieldLimits.Rationale)
        {
            reasons.Add($"Rationale must be at most {FieldLimits.Rationale} characters.");
        }

        return reasons;
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record SignedInUser(string UserId, string Login);

public static class ClientPrincipalReader
{
    public static SignedInUser? Read(HttpRequest request, SubmissionSettings settings)
    {
        if (request.Headers.TryGetValue("x-ms-client-principal", out var header) &&
            !string.IsNullOrWhiteSpace(header))
        {
            try
            {
                var json = Convert.FromBase64String(header.ToString());
                var principal = JsonSerializer.Deserialize(json, ApiJsonContext.Default.ClientPrincipal);
                if (principal is not null &&
                    !string.IsNullOrWhiteSpace(principal.UserId) &&
                    !string.IsNullOrWhiteSpace(principal.UserDetails) &&
                    (principal.IdentityProvider is null ||
                     principal.IdentityProvider.Equals("github", StringComparison.OrdinalIgnoreCase)))
                {
                    return new SignedInUser(principal.UserId, principal.UserDetails);
                }
            }
            catch (FormatException)
            {
                return null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        if (settings.IsDevelopment &&
            request.Headers.TryGetValue("x-local-github-login", out var localLogin) &&
            !string.IsNullOrWhiteSpace(localLogin))
        {
            var login = localLogin.ToString().Trim();
            return new SignedInUser("local:" + login.ToLowerInvariant(), login);
        }

        return null;
    }
}
