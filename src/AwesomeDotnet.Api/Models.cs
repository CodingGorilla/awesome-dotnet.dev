using System.Text.Json.Serialization;

namespace AwesomeDotnet.Api;

public static class SubmissionStates
{
    public const string Received = "received";
    public const string RejectedAuto = "rejected_auto";
    public const string Pending = "pending";
    public const string Accepted = "accepted";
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
    public required string Rationale { get; set; }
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
        Rationale = Rationale,
        State = State,
        RejectionReasons = RejectionReasons,
        Checks = Checks,
        ChecksIncompleteReason = ChecksIncompleteReason,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        CheckedAt = CheckedAt,
        AiReviewPending = NeedsAiReviewRetry()
    };

    public bool NeedsAiReviewRetry() =>
        State == SubmissionStates.Pending &&
        (AiReview is null ||
         AiReview.Status is AiReviewStatuses.MissingConfiguration
             or AiReviewStatuses.Failed
             or AiReviewStatuses.InvalidOutput);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AiReviewPending { get; set; }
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
    public double? CoveragePercent { get; set; }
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
    public string? Description { get; set; }
    public string? Rationale { get; set; }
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

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubmissionRecord))]
[JsonSerializable(typeof(CreateSubmissionRequest))]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(List<SubmissionRecord>))]
[JsonSerializable(typeof(List<CatalogProject>))]
[JsonSerializable(typeof(List<CatalogCategory>))]
[JsonSerializable(typeof(ClientPrincipal))]
[JsonSerializable(typeof(AiModelVerdict))]
[JsonSerializable(typeof(AiReviewRecord))]
internal partial class ApiJsonContext : JsonSerializerContext;
