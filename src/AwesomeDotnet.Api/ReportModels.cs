namespace AwesomeDotnet.Api;

public static class ProblemReportStates
{
    public const string Open = "open";
    public const string Dismissed = "dismissed";
}

public static class ProblemReportReasons
{
    public const string DeadLink = "dead_link";
    public const string WrongCategory = "wrong_category";
    public const string NeedsTagChange = "needs_tag_change";
    public const string WrongOrOutdatedDescription = "wrong_or_outdated_description";
    public const string Duplicate = "duplicate";
    public const string NotDotNet = "not_dotnet";
    public const string Other = "other";

    public static readonly HashSet<string> All =
    [
        DeadLink,
        WrongCategory,
        NeedsTagChange,
        WrongOrOutdatedDescription,
        Duplicate,
        NotDotNet,
        Other
    ];

    public static string Label(string reason) => reason switch
    {
        DeadLink => "Dead link",
        WrongCategory => "Wrong category",
        NeedsTagChange => "Needs a tag change",
        WrongOrOutdatedDescription => "Wrong or outdated description",
        Duplicate => "Duplicate",
        NotDotNet => "Not a .NET project",
        Other => "Other",
        _ => reason
    };
}

public static class CatalogEditStatuses
{
    public const string Pending = "pending";
    public const string Applied = "applied";
}

public static class ListingStatuses
{
    public const string Listed = "listed";
    public const string Archived = "archived";
    public const string Dead = "dead";

    public static readonly HashSet<string> All = [Listed, Archived, Dead];
}

public sealed class ProblemReportRecord
{
    public required string Id { get; set; }
    public required string ProjectId { get; set; }
    public required string ProjectName { get; set; }
    public string? ProjectUrl { get; set; }
    public required string ReporterId { get; set; }
    public required string ReporterLogin { get; set; }
    public required string Reason { get; set; }
    public string? Note { get; set; }
    public string State { get; set; } = ProblemReportStates.Open;
    public required string CreatedAt { get; set; }
    public required string UpdatedAt { get; set; }
    public string? DismissedAt { get; set; }
    public string? DismissedBy { get; set; }
    public List<ReportAuditRecord> Audit { get; set; } = [];
}

public sealed class ReportAuditRecord
{
    public required string Who { get; set; }
    public required string When { get; set; }
    public string? FromState { get; set; }
    public required string ToState { get; set; }
    public required string Reason { get; set; }
}

public sealed class CreateProblemReportRequest
{
    public string? ProjectId { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
}

public sealed class ProblemReportQueueItem
{
    public required string Id { get; set; }
    public required string ProjectId { get; set; }
    public required string ProjectName { get; set; }
    public string? ProjectUrl { get; set; }
    public required string Reason { get; set; }
    public required string ReasonLabel { get; set; }
    public string? Note { get; set; }
    public required string ReporterLogin { get; set; }
    public required string State { get; set; }
    public required string CreatedAt { get; set; }
}

public sealed class ProblemReportDetail
{
    public required ProblemReportRecord Report { get; set; }
    public CatalogEditDetail? Project { get; set; }
    public List<ReportAuditRecord> Audit { get; set; } = [];
}

public sealed class StoredProblemReport
{
    public required ProblemReportRecord Record { get; set; }
    public string? ETag { get; set; }
}

public sealed class CatalogEditRecord
{
    public required string Id { get; set; }
    public required string ProjectId { get; set; }
    public string Status { get; set; } = CatalogEditStatuses.Pending;
    public required string Name { get; set; }
    public required string Description { get; set; }
    public List<string> CategoryIds { get; set; } = [];
    public List<string>? Tags { get; set; }
    public required string Url { get; set; }
    public required string ListingStatus { get; set; }
    public bool Delete { get; set; }
    public CatalogEditSnapshot? Previous { get; set; }
    public required string EditedBy { get; set; }
    public required string CreatedAt { get; set; }
    public required string UpdatedAt { get; set; }
    public string? AppliedAt { get; set; }
    public List<CatalogEditAuditRecord> Audit { get; set; } = [];
}

public sealed class CatalogEditSnapshot
{
    public required string Name { get; set; }
    public required string Description { get; set; }
    public List<string> CategoryIds { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public required string Url { get; set; }
    public required string ListingStatus { get; set; }
    public bool Delete { get; set; }
}

public sealed class CatalogEditAuditRecord
{
    public required string Who { get; set; }
    public required string When { get; set; }
    public required string Reason { get; set; }
    public List<CatalogEditChange> Changes { get; set; } = [];
}

public sealed class CatalogEditChange
{
    public required string Field { get; set; }
    public string? From { get; set; }
    public string? To { get; set; }
}

public sealed class SaveCatalogEditRequest
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public List<string>? CategoryIds { get; set; }
    public List<string>? Tags { get; set; }
    public string? Url { get; set; }
    public string? ListingStatus { get; set; }
    public bool Delete { get; set; }
    public string? ReportId { get; set; }
}

public sealed class CatalogEditDetail
{
    public required string ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public List<string> CategoryIds { get; set; } = [];
    public List<string> Tags { get; set; } = [];
    public required string Url { get; set; }
    public required string ListingStatus { get; set; }
    public string? PublishedName { get; set; }
    public string? PublishedDescription { get; set; }
    public List<string> PublishedCategoryIds { get; set; } = [];
    public List<string> PublishedTags { get; set; } = [];
    public string? PublishedUrl { get; set; }
    public string? PublishedListingStatus { get; set; }
    public bool Delete { get; set; }
    public CatalogEditRecord? PendingEdit { get; set; }
}

public sealed class StoredCatalogEdit
{
    public required CatalogEditRecord Record { get; set; }
    public string? ETag { get; set; }
}
