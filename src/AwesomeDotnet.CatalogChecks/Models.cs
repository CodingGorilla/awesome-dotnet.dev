namespace AwesomeDotnet.CatalogChecks;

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
