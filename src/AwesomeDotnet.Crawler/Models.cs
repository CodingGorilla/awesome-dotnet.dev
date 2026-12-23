using System.Text.Json.Serialization;

namespace AwesomeDotnet.Crawler;

public static class MaintenanceStatus
{
    public const string Active = "active";
    public const string NoLongerMaintained = "no-longer-maintained";
    public const string Unknown = "unknown";
}

public static class ListingStatus
{
    public const string Listed = "listed";
    public const string Archived = "archived";
    public const string Dead = "dead";
}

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
    public string Status { get; set; } = ListingStatus.Listed;
    public string Maintenance { get; set; } = MaintenanceStatus.Unknown;
    public HealthEvidence Health { get; set; } = new();
    public string? AddedAt { get; set; }
    public string? ListedBy { get; set; }
}

public sealed class CrawlerRunRecord
{
    public required string RunId { get; set; }
    public required string StartedAt { get; set; }
    public string? FinishedAt { get; set; }
    public required string UpstreamCommit { get; set; }
    public required string Trigger { get; set; }
    public required string ReferenceDate { get; set; }
    public required string ActivityCutoff { get; set; }
    public int WindowDays { get; set; }
    public RunCounts Counts { get; set; } = new();
}

public sealed class RunCounts
{
    public int EntriesImported { get; set; }
    public int EntriesExcluded { get; set; }
    public int Categories { get; set; }
    public int Active { get; set; }
    public int NoLongerMaintained { get; set; }
    public int Unknown { get; set; }
    public int Archived { get; set; }
    public int ParseProblems { get; set; }
    public int ParseRecoveries { get; set; }
    public int ValidationProblems { get; set; }
}

public sealed class StatusHistoryRecord
{
    public required string ProjectId { get; set; }
    public required string RunId { get; set; }
    public required string ChangedAt { get; set; }
    public required string Field { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Reason { get; set; }
}

public sealed class ParseIssue
{
    public int Line { get; set; }
    public required string Kind { get; set; }
    public required string Message { get; set; }
    public string? Raw { get; set; }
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
    public List<ParseIssue> Problems { get; set; } = [];
    public List<ParseIssue> Recoveries { get; set; } = [];
    public List<ParseIssue> Notes { get; set; } = [];
    public List<ExcludedEntry> Excluded { get; set; } = [];
    public List<MergedEntry> Merged { get; set; } = [];
    public List<LinkSectionItem> OtherLists { get; set; } = [];
    public List<LinkSectionItem> Resources { get; set; } = [];
}

public sealed class ExcludedEntry
{
    public required string Name { get; set; }
    public required string Url { get; set; }
    public int SourceLine { get; set; }
    public required string Reason { get; set; }
}

public sealed class MergedEntry
{
    public required string Name { get; set; }
    public required string ProjectId { get; set; }
    public List<int> SourceLines { get; set; } = [];
    public List<string> CategoryIds { get; set; } = [];
}

public sealed class ValidationIssue
{
    public required string ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public required string Message { get; set; }
}

public sealed class ValidationReport
{
    public required string RunId { get; set; }
    public required string CheckedAt { get; set; }
    public required string ReferenceDate { get; set; }
    public required string ActivityCutoff { get; set; }
    public List<ValidationIssue> Problems { get; set; } = [];
    public List<NonGitHubResolution> NonGitHub { get; set; } = [];
}

public sealed class NonGitHubResolution
{
    public required string ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Url { get; set; }
    public required string HostKind { get; set; }
    public string? ResolvedRepo { get; set; }
    public string? SignalUsed { get; set; }
    public string? SignalDate { get; set; }
    public required string Maintenance { get; set; }
    public string? Notes { get; set; }
}

public sealed class ParsedReadme
{
    public List<CategoryRecord> Categories { get; set; } = [];
    public List<ParsedEntry> Entries { get; set; } = [];
    public List<LinkSectionItem> OtherLists { get; set; } = [];
    public List<LinkSectionItem> Resources { get; set; } = [];
    public List<ParseIssue> Problems { get; set; } = [];
    public List<ParseIssue> Recoveries { get; set; } = [];
    public List<ParseIssue> Notes { get; set; } = [];
}

public sealed class ParsedEntry
{
    public required string Name { get; set; }
    public required string Url { get; set; }
    public required string OriginalUrl { get; set; }
    public required string Description { get; set; }
    public List<string> Tags { get; set; } = [];
    public required string CategoryId { get; set; }
    public int SourceLine { get; set; }
    public bool Indented { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(List<ProjectRecord>))]
[JsonSerializable(typeof(List<CategoryRecord>))]
[JsonSerializable(typeof(List<CrawlerRunRecord>))]
[JsonSerializable(typeof(List<StatusHistoryRecord>))]
[JsonSerializable(typeof(ParseReport))]
[JsonSerializable(typeof(ValidationReport))]
internal partial class CatalogJsonContext : JsonSerializerContext;
