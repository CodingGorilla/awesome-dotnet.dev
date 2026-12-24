using System.Text.Json.Serialization;

namespace AwesomeDotnet.Api;

public static class SubmissionStates
{
    public const string Received = "received";
    public const string RejectedAuto = "rejected_auto";
    public const string Pending = "pending";
    public const string Accepted = "accepted";
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Appealed = "appealed";
}

public static class CatalogPublishStatuses
{
    public const string NotPublished = "not_published";
    public const string Published = "published";
}

public static class CheckOutcomes
{
    public const string Pass = "pass";
    public const string Warn = "warn";
    public const string Fail = "fail";
}

public static class AiReviewStatuses
{
    public const string Completed = "completed";
    public const string MissingConfiguration = "missing_configuration";
    public const string Failed = "failed";
    public const string InvalidOutput = "invalid_output";
    public const string Skipped = "skipped";
}

public static class AiOpinions
{
    public const string Pass = "pass";
    public const string Fail = "fail";
    public const string Unclear = "unclear";
}

public static class AiRecommendations
{
    public const string Accept = "accept";
    public const string Reject = "reject";
    public const string NeedsHuman = "needs_human";
}

public static class RoutingOutcomes
{
    public const string HumanReview = "human_review";
    public const string AutoAccepted = "auto_accepted";
    public const string ShadowRecorded = "shadow_recorded";
}

public static class FieldLimits
{
    public const int Url = 2048;
    public const int Title = 200;
    public const int Description = 500;
    public const int Rationale = 1000;
    public const int CategoryId = 80;
    public const int MaxCategories = 5;
    public const int MaxTags = 5;
    public const int Appeal = 500;
    public const int ReviewReason = 1000;
    public const int ReportNote = 500;
}

public sealed class SubmissionRecord
{
    public required string Id { get; set; }
    public string Kind { get; set; } = "new";
    public required string SubmitterId { get; set; }
    public required string SubmitterLogin { get; set; }
    public string? ProjectUrl { get; set; }
    public string? NugetUrl { get; set; }
    public string? NormalizedRepo { get; set; }
    public string? NugetPackageId { get; set; }
    public string? ProposedTitle { get; set; }
    public required string ProposedDescription { get; set; }
    public required string ProposedCategoryId { get; set; }
    public List<string> ProposedCategoryIds { get; set; } = [];
    public required string Rationale { get; set; }
    public List<string> Tags { get; set; } = [];
    public string State { get; set; } = SubmissionStates.Received;
    public List<string> RejectionReasons { get; set; } = [];
    public List<CheckResult> Checks { get; set; } = [];
    public string? ChecksIncompleteReason { get; set; }
    public required string CreatedAt { get; set; }
    public required string UpdatedAt { get; set; }
    public string? CheckedAt { get; set; }
    public AiReviewRecord? AiReview { get; set; }
    public ReviewFacts? ReviewFacts { get; set; }
    public RoutingDecision? Routing { get; set; }
    public string? CatalogPublishStatus { get; set; }
    public string? ReviewerRejectionReason { get; set; }
    public AppealRecord? Appeal { get; set; }
    public List<AuditRecord> Audit { get; set; } = [];
    public List<string> InjectionFlags { get; set; } = [];

    public SubmissionRecord ToPublic() => new()
    {
        Id = Id,
        Kind = Kind,
        SubmitterId = SubmitterId,
        SubmitterLogin = SubmitterLogin,
        ProjectUrl = ProjectUrl,
        NugetUrl = NugetUrl,
        NormalizedRepo = NormalizedRepo,
        NugetPackageId = NugetPackageId,
        ProposedTitle = ProposedTitle,
        ProposedDescription = ProposedDescription,
        ProposedCategoryId = ProposedCategoryId,
        ProposedCategoryIds = ResolvedCategoryIds(),
        Rationale = Rationale,
        Tags = Tags,
        State = State,
        RejectionReasons = RejectionReasons,
        Checks = Checks,
        ChecksIncompleteReason = ChecksIncompleteReason,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        CheckedAt = CheckedAt,
        CatalogPublishStatus = CatalogPublishStatus,
        ReviewerRejectionReason = ReviewerRejectionReason,
        Appeal = Appeal,
        AiReviewPending = NeedsAiReviewRetry(),
        CanAppeal = AllowsAppeal()
    };

    public List<string> ResolvedCategoryIds()
    {
        var ids = (ProposedCategoryIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (ids.Count == 0 && !string.IsNullOrWhiteSpace(ProposedCategoryId))
        {
            ids.Add(ProposedCategoryId.Trim());
        }

        return ids;
    }

    public bool NeedsAiReviewRetry() =>
        State == SubmissionStates.Pending &&
        (AiReview is null ||
         AiReview.Status is AiReviewStatuses.MissingConfiguration
             or AiReviewStatuses.Failed
             or AiReviewStatuses.InvalidOutput);

    public bool AllowsAppeal() =>
        Appeal is null &&
        State is SubmissionStates.RejectedAuto or SubmissionStates.Rejected;

    public bool IsWaitingOnReviewer() =>
        State is SubmissionStates.Pending
            or SubmissionStates.RejectedAuto
            or SubmissionStates.Accepted
            or SubmissionStates.Appealed;

    public bool IsApprovedUnpublished() =>
        State is SubmissionStates.Approved or SubmissionStates.Accepted &&
        !string.Equals(CatalogPublishStatus, CatalogPublishStatuses.Published, StringComparison.OrdinalIgnoreCase);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AiReviewPending { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanAppeal { get; set; }
}

public sealed class CheckResult
{
    public required string Id { get; set; }
    public required string Target { get; set; }
    public required string Outcome { get; set; }
    public required string Reason { get; set; }
}

public sealed class AiReviewRecord
{
    public required string Status { get; set; }
    public string? StandardsVersion { get; set; }
    public string? Model { get; set; }
    public string? IncompleteReason { get; set; }
    public AiCriterionOpinion? GenerallyUseful { get; set; }
    public AiCriterionOpinion? DocumentationQuality { get; set; }
    public string? OverallRecommendation { get; set; }
    public string? OverallReason { get; set; }
    public string? ReviewedAt { get; set; }
    public int AttemptCount { get; set; }
}

public sealed class AiCriterionOpinion
{
    public required string Opinion { get; set; }
    public required string Reason { get; set; }
}

public sealed class ReviewFacts
{
    public bool IsGitHub { get; set; }
    public bool CommercialOrProprietary { get; set; }
    public string? CommercialReason { get; set; }
    public string? MaintenanceStatus { get; set; }
    public string? LastActivityAt { get; set; }
    public int? OpenIssues { get; set; }
    public string? LatestVersion { get; set; }
    public bool TestsFound { get; set; }
    public string? TestsFoundSource { get; set; }
    public double? CoveragePercent { get; set; }
    public string? CoverageReportingNote { get; set; }
    public int StabilityScore { get; set; }
    public List<string> StabilityNotes { get; set; } = [];
    public string? ReadmeExcerpt { get; set; }
}

public sealed class RoutingDecision
{
    public required string Outcome { get; set; }
    public required string Reason { get; set; }
    public bool ShadowMode { get; set; }
    public string? DecidedAt { get; set; }
}

public sealed class AppealRecord
{
    public required string Text { get; set; }
    public required string SubmittedAt { get; set; }
    public required string SubmitterLogin { get; set; }
}

public sealed class AuditRecord
{
    public required string Who { get; set; }
    public required string When { get; set; }
    public string? FromState { get; set; }
    public required string ToState { get; set; }
    public required string Reason { get; set; }
}

public sealed class AiModelVerdict
{
    public AiCriterionOpinion? GenerallyUseful { get; set; }
    public AiCriterionOpinion? DocumentationQuality { get; set; }
    public string? OverallRecommendation { get; set; }
    public string? OverallReason { get; set; }
}

public sealed class CreateSubmissionRequest
{
    public string? Title { get; set; }
    public string? ProjectUrl { get; set; }
    public string? NugetUrl { get; set; }
    public string? ProposedCategoryId { get; set; }
    public List<string>? ProposedCategoryIds { get; set; }
    public string? Description { get; set; }
    public string? Rationale { get; set; }
    public List<string>? Tags { get; set; }
}

public sealed class ReviewDecisionRequest
{
    public string? Reason { get; set; }
}

public sealed class ReviewTagsRequest
{
    public List<string>? Tags { get; set; }
}

public sealed class AppealRequest
{
    public string? Text { get; set; }
}

public sealed class ReviewQueueItem
{
    public required string Id { get; set; }
    public required string SubmitterLogin { get; set; }
    public string? ProposedTitle { get; set; }
    public string? ProjectUrl { get; set; }
    public string? NugetUrl { get; set; }
    public required string ProposedCategoryId { get; set; }
    public List<string> ProposedCategoryIds { get; set; } = [];
    public required string State { get; set; }
    public required string CreatedAt { get; set; }
    public required string UpdatedAt { get; set; }
    public bool IsAppeal { get; set; }
    public bool IsAutoRejection { get; set; }
    public bool IsNonGitHub { get; set; }
    public bool IsCommercial { get; set; }
    public List<string> QueueReasons { get; set; } = [];
}

public sealed class ReviewDetail
{
    public required SubmissionRecord Submission { get; set; }
    public List<AuditRecord> Audit { get; set; } = [];
    public bool IsAppeal { get; set; }
    public bool IsAutoRejection { get; set; }
    public bool IsNonGitHub { get; set; }
    public bool IsCommercial { get; set; }
}

public sealed class ApiError
{
    public required string Error { get; set; }
    public List<string> Reasons { get; set; } = [];
}

public sealed class CatalogProject
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Url { get; set; }
    public string? OriginalUrl { get; set; }
    public string? NormalizedRepo { get; set; }
    public string? Description { get; set; }
    public List<string> CategoryIds { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public string? Status { get; set; }
    public CatalogHealth? Health { get; set; }
}

public sealed class CatalogHealth
{
    public string? ResolvedUrl { get; set; }
    public string? ResolvedRepo { get; set; }
}

public sealed class CatalogCategory
{
    public required string Id { get; set; }
    public required string Name { get; set; }
}

public sealed class ClientPrincipal
{
    public string? IdentityProvider { get; set; }
    public string? UserId { get; set; }
    public string? UserDetails { get; set; }
    public List<string>? UserRoles { get; set; }
}

public sealed class StoredSubmission
{
    public required SubmissionRecord Record { get; set; }
    public string? ETag { get; set; }
}

public sealed class SubmissionConcurrencyException : Exception
{
    public SubmissionConcurrencyException()
        : base("The submission was updated by another request.")
    {
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubmissionRecord))]
[JsonSerializable(typeof(CreateSubmissionRequest))]
[JsonSerializable(typeof(ReviewDecisionRequest))]
[JsonSerializable(typeof(ReviewTagsRequest))]
[JsonSerializable(typeof(AppealRequest))]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(List<SubmissionRecord>))]
[JsonSerializable(typeof(List<ReviewQueueItem>))]
[JsonSerializable(typeof(ReviewDetail))]
[JsonSerializable(typeof(List<AuditRecord>))]
[JsonSerializable(typeof(List<CatalogProject>))]
[JsonSerializable(typeof(List<CatalogCategory>))]
[JsonSerializable(typeof(ClientPrincipal))]
[JsonSerializable(typeof(AiModelVerdict))]
[JsonSerializable(typeof(AiReviewRecord))]
[JsonSerializable(typeof(ProblemReportRecord))]
[JsonSerializable(typeof(CreateProblemReportRequest))]
[JsonSerializable(typeof(List<ProblemReportRecord>))]
[JsonSerializable(typeof(List<ProblemReportQueueItem>))]
[JsonSerializable(typeof(ProblemReportDetail))]
[JsonSerializable(typeof(List<ReportAuditRecord>))]
[JsonSerializable(typeof(CatalogEditRecord))]
[JsonSerializable(typeof(SaveCatalogEditRequest))]
[JsonSerializable(typeof(CatalogEditDetail))]
[JsonSerializable(typeof(List<CatalogEditAuditRecord>))]
internal partial class ApiJsonContext : JsonSerializerContext;
