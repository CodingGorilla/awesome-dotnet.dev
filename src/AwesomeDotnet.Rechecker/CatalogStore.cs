using System.Text.Json;
using AwesomeDotnet.CatalogChecks;

namespace AwesomeDotnet.Rechecker;

public sealed class CatalogStore
{
    public CatalogStore(string dataDirectory)
    {
        DataDirectory = dataDirectory;
    }

    public string DataDirectory { get; }
    public string ProjectsPath => Path.Combine(DataDirectory, "projects.json");
    public string HistoryPath => Path.Combine(DataDirectory, "status-history.json");

    public List<ProjectRecord> LoadProjects() => Load(ProjectsPath, RecheckJsonContext.Default.ListProjectRecord);

    public List<StatusHistoryRecord> LoadHistory() => Load(HistoryPath, RecheckJsonContext.Default.ListStatusHistoryRecord);

    public void SaveProjects(List<ProjectRecord> projects) =>
        Write(ProjectsPath, projects, RecheckJsonContext.Default.ListProjectRecord);

    public void SaveHistory(List<StatusHistoryRecord> history) =>
        Write(HistoryPath, history, RecheckJsonContext.Default.ListStatusHistoryRecord);

    private static List<T> Load<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<List<T>> typeInfo)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        var json = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize(json, typeInfo) ?? [];
    }

    private static void Write<T>(string path, T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        var json = JsonSerializer.Serialize(value, typeInfo) + Environment.NewLine;
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }
}
