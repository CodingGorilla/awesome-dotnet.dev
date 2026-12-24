using System.Text.Json.Serialization;

namespace AwesomeDotnet.Core;

public static class CatalogEditStatuses
{
    public const string Pending = "pending";
    public const string Applied = "applied";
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

public sealed class StoredCatalogEdit
{
    public required CatalogEditRecord Record { get; set; }
    public string? ETag { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(CatalogEditRecord))]
[JsonSerializable(typeof(List<CatalogEditAuditRecord>))]
internal partial class CatalogEditJsonContext : JsonSerializerContext;
