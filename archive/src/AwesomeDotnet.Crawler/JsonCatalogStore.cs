using System.Text.Json;

namespace AwesomeDotnet.Crawler;

public sealed class JsonCatalogStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public JsonCatalogStore(string dataDirectory)
    {
        DataDirectory = dataDirectory;
    }

    public string DataDirectory { get; }

    public string ProjectsPath => Path.Combine(DataDirectory, "projects.json");
    public string CategoriesPath => Path.Combine(DataDirectory, "categories.json");
    public string RunsPath => Path.Combine(DataDirectory, "crawler-runs.json");
    public string HistoryPath => Path.Combine(DataDirectory, "status-history.json");
    public string ParseReportPath => Path.Combine(DataDirectory, "parse-report.json");
    public string ValidationReportPath => Path.Combine(DataDirectory, "validation-report.json");

    public List<ProjectRecord> LoadProjects() => LoadList<ProjectRecord>(ProjectsPath);
    public List<CategoryRecord> LoadCategories() => LoadList<CategoryRecord>(CategoriesPath);
    public List<CrawlerRunRecord> LoadRuns() => LoadList<CrawlerRunRecord>(RunsPath);
    public List<StatusHistoryRecord> LoadHistory() => LoadList<StatusHistoryRecord>(HistoryPath);

    public void Save(
        List<ProjectRecord> projects,
        List<CategoryRecord> categories,
        List<CrawlerRunRecord> runs,
        List<StatusHistoryRecord> history,
        ParseReport parseReport,
        ValidationReport validationReport)
    {
        Directory.CreateDirectory(DataDirectory);
        Write(ProjectsPath, projects.OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToList());
        Write(CategoriesPath, categories.OrderBy(c => c.Order).ToList());
        Write(RunsPath, runs);
        Write(HistoryPath, history);
        Write(ParseReportPath, parseReport);
        Write(ValidationReportPath, validationReport);
    }

    private static List<T> LoadList<T>(string path)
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

        return JsonSerializer.Deserialize<List<T>>(json, Options) ?? [];
    }

    private static void Write<T>(string path, T value)
    {
        var json = JsonSerializer.Serialize(value, Options) + Environment.NewLine;
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }
}
