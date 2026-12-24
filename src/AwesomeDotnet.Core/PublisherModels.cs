using System.Text.Json.Serialization;

namespace AwesomeDotnet.Core;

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
    public List<string> ProposedCategoryIds { get; set; } = [];
    public string Rationale { get; set; } = "";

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
    public List<string> Tags { get; set; } = [];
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
