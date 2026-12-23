using System.Text.Json.Serialization;

namespace AwesomeDotnet.SiteBuilder;

public sealed class CategoryRecord
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public string? ParentId { get; set; }
    public int Order { get; set; }
    public string? Description { get; set; }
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

public sealed class LinkSectionItem
{
    public required string Name { get; set; }
    public required string Url { get; set; }
    public string? Description { get; set; }
    public int SourceLine { get; set; }
}

public sealed class ParseReport
{
    public required string UpstreamCommit { get; set; }
    public required string ParsedAt { get; set; }
    public int CategoryCount { get; set; }
    public int SubcategoryCount { get; set; }
    public int RawEntryCount { get; set; }
    public int ImportedEntryCount { get; set; }
    public int MergedDuplicateCount { get; set; }
    public int ExcludedCount { get; set; }
    public List<LinkSectionItem> OtherLists { get; set; } = [];
    public List<LinkSectionItem> Resources { get; set; } = [];
}

public sealed class SearchIndex
{
    public required string GeneratedFrom { get; set; }
    public required string[] Fields { get; set; }
    public required List<SearchDocument> Documents { get; set; }
}

public sealed class SearchDocument
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public required string Description { get; set; }
    public required List<string> CategoryIds { get; set; }
    public required List<string> Categories { get; set; }
    public required List<string> Tags { get; set; }
    public string? Owner { get; set; }
    public string? NormalizedRepo { get; set; }
    public required string Status { get; set; }
    public required string Maintenance { get; set; }
    public bool Archived { get; set; }
    public string? AddedAt { get; set; }
    public int SourceLine { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(List<ProjectRecord>))]
[JsonSerializable(typeof(List<CategoryRecord>))]
[JsonSerializable(typeof(ParseReport))]
[JsonSerializable(typeof(SearchIndex))]
internal partial class SiteJsonContext : JsonSerializerContext;
