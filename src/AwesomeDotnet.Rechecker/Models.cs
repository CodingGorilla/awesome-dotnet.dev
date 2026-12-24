using System.Text.Json.Serialization;
using AwesomeDotnet.CatalogChecks;

namespace AwesomeDotnet.Rechecker;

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
internal partial class RecheckJsonContext : JsonSerializerContext;
