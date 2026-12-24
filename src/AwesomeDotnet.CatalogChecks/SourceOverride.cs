using System.Text.Json;

namespace AwesomeDotnet.CatalogChecks;

public sealed class SourceOverride
{
    public required string ProjectId { get; set; }
    public string? GitHubRepo { get; set; }
    public string? ReleaseNotesUrl { get; set; }
    public string? Reason { get; set; }

    public static List<SourceOverride> Load(string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "source-overrides.json");
        if (!File.Exists(path))
        {
            return [];
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<SourceOverride>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? [];
    }
}
