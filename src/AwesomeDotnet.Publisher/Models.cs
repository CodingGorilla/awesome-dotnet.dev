using System.Text.Json.Serialization;

namespace AwesomeDotnet.Publisher;

public sealed class SubmissionRecord
{
    public required string Id { get; set; }
    public required string SubmitterLogin { get; set; }
    public string? ProjectUrl { get; set; }
    public string? NugetUrl { get; set; }
    public string? NormalizedRepo { get; set; }
    public string? ProposedTitle { get; set; }
    public required string ProposedDescription { get; set; }
    public required string ProposedCategoryId { get; set; }
    public string Rationale { get; set; } = "";
    public string State { get; set; } = "";
    public required string CreatedAt { get; set; }
    public required string UpdatedAt { get; set; }
    public string? CatalogPublishStatus { get; set; }
    public ReviewFacts? ReviewFacts { get; set; }
    public AppealRecord? Appeal { get; set; }
    public List<string> InjectionFlags { get; set; } = [];
    public List<AuditRecord> Audit { get; set; } = [];
}

public sealed class ReviewFacts
{
    public string? MaintenanceStatus { get; set; }
    public string? LastActivityAt { get; set; }
    public string? ReadmeExcerpt { get; set; }
}

public sealed class AppealRecord
{
    public string? Text { get; set; }
}

public sealed class AuditRecord
{
    public required string Who { get; set; }
    public required string When { get; set; }
    public string? FromState { get; set; }
    public required string ToState { get; set; }
    public required string Reason { get; set; }
}

public sealed class StoredSubmission
{
    public required SubmissionRecord Record { get; set; }
    public string? ETag { get; set; }
}

public sealed class ProjectRecord
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public required string OriginalUrl { get; set; }
    public string? NormalizedRepo { get; set; }
    public required string Description { get; set; }
    public List<string> CategoryIds { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public string Source { get; set; } = "quozd-snapshot";
    public int SourceLine { get; set; }
    public List<int> SourceLines { get; set; } = [];
    public string Status { get; set; } = "listed";
    public string Maintenance { get; set; } = "unknown";
    public HealthEvidence Health { get; set; } = new();
    public string? AddedAt { get; set; }
    public string? ListedBy { get; set; }
}

public sealed class HealthEvidence
{
    public string? LastCheckedAt { get; set; }
    public int? HttpStatus { get; set; }
    public bool? RepoArchived { get; set; }
    public string? LastCommitAt { get; set; }
    public string? LastIssueOrPrActivityAt { get; set; }
    public string? LastReleaseAt { get; set; }
    public string? License { get; set; }
    public int ConsecutiveFailures { get; set; }
    public string? SignalUsed { get; set; }
    public string? SignalDate { get; set; }
    public string? ResolvedUrl { get; set; }
    public string? ResolvedRepo { get; set; }
    public string? Notes { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SubmissionRecord))]
[JsonSerializable(typeof(List<AuditRecord>))]
internal partial class SubmissionJsonContext : JsonSerializerContext;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(List<ProjectRecord>))]
internal partial class CatalogJsonContext : JsonSerializerContext;
