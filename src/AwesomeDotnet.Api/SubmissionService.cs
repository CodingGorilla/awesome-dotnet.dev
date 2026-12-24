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

        if (_settings.IsDeniedSubmitter(principal.Login))
        {
            return (StatusCodes.Status403Forbidden, new ApiError { Error = "This GitHub account is not allowed to submit." });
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

        var deniedUrlReasons = DeniedUrlReasons(payload);
        if (deniedUrlReasons.Count > 0)
        {
            return (StatusCodes.Status400BadRequest, new ApiError
            {
                Error = "Submission is not allowed.",
                Reasons = deniedUrlReasons
            });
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
        var openCount = mine.Count(item =>
            item.State is SubmissionStates.Received or SubmissionStates.Pending or SubmissionStates.Appealed);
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
            Tags = CommercialTags.Merge([], payload.Tags),
            State = SubmissionStates.Received,
            CreatedAt = now,
            UpdatedAt = now
        };
        AuditTrail.Record(record, principal.Login, fromState: null, SubmissionStates.Received, "Submission stored.", now);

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

        if (stored.Record.State is SubmissionStates.RejectedAuto or SubmissionStates.Rejected or SubmissionStates.Appealed
            or SubmissionStates.Approved)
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
            .Where(item => item.IsWaitingOnReviewer())
            .OrderByDescending(item => item.State == SubmissionStates.Appealed)
            .ThenByDescending(item => item.CreatedAt)
            .Select(ToQueueItem)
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

        var audit = stored.Record.Audit.Count > 0
            ? stored.Record.Audit
            : (await _store.GetAuditAsync(id, cancellationToken)).ToList();
        stored.Record.InjectionFlags = InjectionScanner.Scan(stored.Record);
        return (StatusCodes.Status200OK, new ReviewDetail
        {
            Submission = stored.Record,
            Audit = audit,
            IsAppeal = stored.Record.State == SubmissionStates.Appealed || stored.Record.Appeal is not null,
            IsAutoRejection = stored.Record.State == SubmissionStates.RejectedAuto,
            IsNonGitHub = IsNonGitHub(stored.Record),
            IsCommercial = stored.Record.ReviewFacts?.CommercialOrProprietary == true
        });
    }

    public async Task<(int Status, object Body)> ApproveAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        var (tagsPayload, tagsError) = await ReadOptionalTagsAsync(request, cancellationToken);
        if (tagsError is not null)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = tagsError });
        }

        return await DecideAsync(
            id,
            reviewer.User!.Login,
            approve: true,
            reason: "Approved by reviewer. Catalog publishing is batched.",
            tagsPayload?.Tags,
            cancellationToken);
    }

    public async Task<(int Status, object Body)> SaveTagsAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        ReviewTagsRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(
                request.Body,
                ApiJsonContext.Default.ReviewTagsRequest,
                cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        if (!CommercialTags.TryNormalize(payload?.Tags, out var selected, out var tagError))
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = tagError ?? "Tags are invalid." });
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        if (!CanEditSubmissionTags(stored.Record))
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "Tags can be changed only while the submission is waiting on a reviewer and unpublished."
            });
        }

        var record = stored.Record;
        var merged = CommercialTags.Merge(record.Tags, selected);
        if (record.Tags.SequenceEqual(merged, StringComparer.Ordinal))
        {
            return (StatusCodes.Status200OK, ReviewDetailFor(record, record.State));
        }

        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.Tags = merged;
        record.UpdatedAt = now;
        ApplyCommercialTagFacts(record);
        AuditTrail.Record(record, reviewer.User!.Login, record.State, record.State, "Reviewer updated commercial tags.", now);

        try
        {
            await _store.SaveAsync(record, stored.ETag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The submission changed while the tags were being saved. Reload and try again."
            });
        }

        return (StatusCodes.Status200OK, ReviewDetailFor(record, record.State));
    }

    public async Task<(int Status, object Body)> RejectAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var reviewer = RequireReviewer(request);
        if (reviewer.Error is not null)
        {
            return reviewer.Error.Value;
        }

        ReviewDecisionRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(
                request.Body,
                ApiJsonContext.Default.ReviewDecisionRequest,
                cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        var reason = payload?.Reason?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(reason))
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "A rejection reason is required." });
        }

        if (reason.Length > FieldLimits.ReviewReason)
        {
            return (StatusCodes.Status400BadRequest, new ApiError
            {
                Error = $"Rejection reason must be at most {FieldLimits.ReviewReason} characters."
            });
        }

        return await DecideAsync(id, reviewer.User!.Login, approve: false, reason, requestedTags: null, cancellationToken);
    }

    public async Task<(int Status, object Body)> AppealAsync(
        HttpRequest request,
        string id,
        CancellationToken cancellationToken)
    {
        var principal = ClientPrincipalReader.Read(request, _settings);
        if (principal is null)
        {
            return (StatusCodes.Status401Unauthorized, new ApiError { Error = "Sign in with GitHub to appeal." });
        }

        AppealRequest? payload;
        try
        {
            payload = await JsonSerializer.DeserializeAsync(request.Body, ApiJsonContext.Default.AppealRequest, cancellationToken);
        }
        catch (JsonException)
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Request body must be JSON." });
        }

        var text = payload?.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(text))
        {
            return (StatusCodes.Status400BadRequest, new ApiError { Error = "Appeal text is required." });
        }

        if (text.Length > FieldLimits.Appeal)
        {
            return (StatusCodes.Status400BadRequest, new ApiError
            {
                Error = $"Appeal text must be at most {FieldLimits.Appeal} characters."
            });
        }

        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null || stored.Record.SubmitterId != principal.UserId)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        if (stored.Record.Appeal is not null)
        {
            return (StatusCodes.Status409Conflict, new ApiError { Error = "This submission has already been appealed." });
        }

        if (!stored.Record.AllowsAppeal())
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "Only a rejected submission can be appealed."
            });
        }

        var record = stored.Record;
        var fromState = record.State;
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.Appeal = new AppealRecord
        {
            Text = text,
            SubmittedAt = now,
            SubmitterLogin = principal.Login
        };
        record.State = SubmissionStates.Appealed;
        record.UpdatedAt = now;
        record.InjectionFlags = InjectionScanner.Scan(record);
        AuditTrail.Record(record, principal.Login, fromState, record.State, "Submitter appealed the rejection.", now);

        try
        {
            await _store.SaveAsync(record, stored.ETag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The submission changed while the appeal was being saved. Reload and try again."
            });
        }

        return (StatusCodes.Status200OK, record.ToPublic());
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
            rationale = FieldLimits.Rationale,
            appeal = FieldLimits.Appeal,
            reviewReason = FieldLimits.ReviewReason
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
        var fromState = record.State;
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

        AuditTrail.RecordIfChanged(
            record,
            "system",
            fromState,
            result.Completed
                ? (record.State == SubmissionStates.RejectedAuto
                    ? "Deterministic checks failed."
                    : "Deterministic checks passed.")
                : "Deterministic checks did not finish.");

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
        var fromState = record.State;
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

        record.InjectionFlags = InjectionScanner.Scan(record);
        AuditTrail.RecordIfChanged(
            record,
            "system",
            fromState,
            record.Routing?.Reason ?? "AI review finished.");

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

    private async Task<(int Status, object Body)> DecideAsync(
        string id,
        string reviewerLogin,
        bool approve,
        string reason,
        List<string>? requestedTags,
        CancellationToken cancellationToken)
    {
        var stored = await _store.GetAsync(id, cancellationToken);
        if (stored is null)
        {
            return (StatusCodes.Status404NotFound, new ApiError { Error = "Submission was not found." });
        }

        if (!stored.Record.IsWaitingOnReviewer())
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "This submission is not waiting on a reviewer."
            });
        }

        var record = stored.Record;
        if (requestedTags is not null)
        {
            if (!CommercialTags.TryNormalize(requestedTags, out var selected, out var tagError))
            {
                return (StatusCodes.Status400BadRequest, new ApiError { Error = tagError ?? "Tags are invalid." });
            }

            record.Tags = CommercialTags.Merge(record.Tags, selected);
            ApplyCommercialTagFacts(record);
        }

        var fromState = record.State;
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.UpdatedAt = now;
        if (approve)
        {
            record.State = SubmissionStates.Approved;
            record.CatalogPublishStatus = CatalogPublishStatuses.NotPublished;
            record.ReviewerRejectionReason = null;
            record.RejectionReasons = [];
        }
        else
        {
            record.State = SubmissionStates.Rejected;
            record.ReviewerRejectionReason = reason;
            record.RejectionReasons = [reason];
            record.CatalogPublishStatus = null;
        }

        AuditTrail.Record(record, reviewerLogin, fromState, record.State, reason, now);

        try
        {
            await _store.SaveAsync(record, stored.ETag, cancellationToken);
        }
        catch (SubmissionConcurrencyException)
        {
            return (StatusCodes.Status409Conflict, new ApiError
            {
                Error = "The submission changed while the decision was being saved. Reload and try again."
            });
        }

        var audit = record.Audit;
        return (StatusCodes.Status200OK, new ReviewDetail
        {
            Submission = record,
            Audit = audit,
            IsAppeal = record.Appeal is not null,
            IsAutoRejection = fromState == SubmissionStates.RejectedAuto,
            IsNonGitHub = IsNonGitHub(record),
            IsCommercial = record.ReviewFacts?.CommercialOrProprietary == true
        });
    }

    private static ReviewQueueItem ToQueueItem(SubmissionRecord record)
    {
        var reasons = new List<string>();
        var isAppeal = record.State == SubmissionStates.Appealed;
        var isAuto = record.State == SubmissionStates.RejectedAuto;
        var isNonGitHub = IsNonGitHub(record);
        var isCommercial = record.ReviewFacts?.CommercialOrProprietary == true;
        if (isAppeal)
        {
            reasons.Add("Appeal");
        }

        if (isAuto)
        {
            reasons.Add("Auto-rejection");
        }

        if (record.State == SubmissionStates.Pending)
        {
            reasons.Add("Pending");
        }

        if (record.State == SubmissionStates.Accepted)
        {
            reasons.Add(string.Equals(record.CatalogPublishStatus, CatalogPublishStatuses.Published, StringComparison.OrdinalIgnoreCase)
                ? "Auto-accepted and published, still available for review"
                : "Auto-accepted, still available for review");
        }

        if (isNonGitHub)
        {
            reasons.Add("Non-GitHub");
        }

        if (isCommercial)
        {
            reasons.Add("Commercial or proprietary");
        }

        return new ReviewQueueItem
        {
            Id = record.Id,
            SubmitterLogin = record.SubmitterLogin,
            ProposedTitle = record.ProposedTitle,
            ProjectUrl = record.ProjectUrl,
            NugetUrl = record.NugetUrl,
            ProposedCategoryId = record.ProposedCategoryId,
            State = record.State,
            CreatedAt = record.CreatedAt,
            UpdatedAt = record.UpdatedAt,
            IsAppeal = isAppeal,
            IsAutoRejection = isAuto,
            IsNonGitHub = isNonGitHub,
            IsCommercial = isCommercial,
            QueueReasons = reasons
        };
    }

    private static bool IsNonGitHub(SubmissionRecord record)
    {
        if (record.ReviewFacts is not null)
        {
            return !record.ReviewFacts.IsGitHub;
        }

        return string.IsNullOrWhiteSpace(record.ProjectUrl) ||
               UrlNormalizer.TryParseGitHub(record.ProjectUrl) is null;
    }

    private List<string> DeniedUrlReasons(CreateSubmissionRequest? payload)
    {
        var reasons = new List<string>();
        if (_settings.IsDeniedUrl(payload?.ProjectUrl))
        {
            reasons.Add("This project URL is not allowed.");
        }

        if (_settings.IsDeniedUrl(payload?.NugetUrl))
        {
            reasons.Add("This NuGet URL is not allowed.");
        }

        return reasons;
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

        if (!CommercialTags.TryNormalize(payload.Tags, out _, out var tagError) && tagError is not null)
        {
            reasons.Add(tagError);
        }

        return reasons;
    }

    private static bool CanEditSubmissionTags(SubmissionRecord record) =>
        record.IsWaitingOnReviewer() &&
        !string.Equals(record.CatalogPublishStatus, CatalogPublishStatuses.Published, StringComparison.OrdinalIgnoreCase);

    private static void ApplyCommercialTagFacts(SubmissionRecord record)
    {
        if (!CommercialTags.IndicatesCommercial(record.Tags))
        {
            return;
        }

        record.ReviewFacts ??= new ReviewFacts();
        record.ReviewFacts.CommercialOrProprietary = true;
        record.ReviewFacts.CommercialReason ??= "The submission includes a commercial or proprietary tag.";
    }

    private static ReviewDetail ReviewDetailFor(SubmissionRecord record, string fromState) => new()
    {
        Submission = record,
        Audit = record.Audit,
        IsAppeal = record.Appeal is not null,
        IsAutoRejection = fromState == SubmissionStates.RejectedAuto,
        IsNonGitHub = IsNonGitHub(record),
        IsCommercial = record.ReviewFacts?.CommercialOrProprietary == true
    };

    private static async Task<(ReviewTagsRequest? Payload, string? Error)> ReadOptionalTagsAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(request.Body, leaveOpen: true);
        var text = await reader.ReadToEndAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        try
        {
            return (JsonSerializer.Deserialize(text, ApiJsonContext.Default.ReviewTagsRequest), null);
        }
        catch (JsonException)
        {
            return (null, "Request body must be JSON.");
        }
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
