using System.Text.Json.Serialization;

namespace AwesomeDotnet.Core;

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

public sealed class ListingFields
{
    public required string Name { get; init; }
    public required string Url { get; init; }
    public required string OriginalUrl { get; init; }
    public required string Description { get; init; }
    public required List<string> CategoryIds { get; init; }
    public required List<string> Tags { get; init; }
    public required string Source { get; init; }
    public int SourceLine { get; init; }
    public required List<int> SourceLines { get; init; }
    public string? AddedAt { get; init; }
    public string? ListedBy { get; init; }

    public static ListingFields From(ProjectRecord project) => new()
    {
        Name = project.Name,
        Url = project.Url,
        OriginalUrl = project.OriginalUrl,
        Description = project.Description,
        CategoryIds = [.. project.CategoryIds],
        Tags = [.. project.Tags],
        Source = project.Source,
        SourceLine = project.SourceLine,
        SourceLines = [.. project.SourceLines],
        AddedAt = project.AddedAt,
        ListedBy = project.ListedBy
    };

    public void Restore(ProjectRecord project)
    {
        project.Name = Name;
        project.Url = Url;
        project.OriginalUrl = OriginalUrl;
        project.Description = Description;
        project.CategoryIds = [.. CategoryIds];
        project.Tags = [.. Tags];
        project.Source = Source;
        project.SourceLine = SourceLine;
        project.SourceLines = [.. SourceLines];
        project.AddedAt = AddedAt;
        project.ListedBy = ListedBy;
    }
}

public sealed class ProjectSnapshot
{
    public required string Id { get; init; }
    public required string Status { get; init; }
    public required string Maintenance { get; init; }
    public bool? RepoArchived { get; init; }
    public int ConsecutiveFailures { get; init; }

    public static ProjectSnapshot From(ProjectRecord project) => new()
    {
        Id = project.Id,
        Status = project.Status,
        Maintenance = project.Maintenance,
        RepoArchived = project.Health.RepoArchived,
        ConsecutiveFailures = project.Health.ConsecutiveFailures
    };
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(List<ProjectRecord>))]
[JsonSerializable(typeof(List<StatusHistoryRecord>))]
[JsonSerializable(typeof(ValidationReport))]
internal partial class RecheckJsonContext : JsonSerializerContext;
