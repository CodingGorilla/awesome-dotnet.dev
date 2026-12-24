using System.Text;
using System.Text.Json;

namespace AwesomeDotnet.SiteBuilder;

public sealed class SiteBuilder
{
    public static readonly string[] PublicDataFiles =
    [
        "projects.json",
        "categories.json",
        "crawler-runs.json",
        "status-history.json",
        "parse-report.json",
        "validation-report.json",
        "source-overrides.json"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public SiteBuilder(string repoRoot, string siteDirectory, string dataDirectory, string outputDirectory)
    {
        RepoRoot = repoRoot;
        SiteDirectory = siteDirectory;
        DataDirectory = dataDirectory;
        OutputDirectory = outputDirectory;
    }

    public string RepoRoot { get; }
    public string SiteDirectory { get; }
    public string DataDirectory { get; }
    public string OutputDirectory { get; }

    public void Build()
    {
        if (!Directory.Exists(SiteDirectory))
        {
            throw new DirectoryNotFoundException($"Site source directory was not found: {SiteDirectory}");
        }

        if (!Directory.Exists(DataDirectory))
        {
            throw new DirectoryNotFoundException($"Catalog data directory was not found: {DataDirectory}");
        }

        var projects = Load<List<ProjectRecord>>(Path.Combine(DataDirectory, "projects.json"))
            ?? throw new InvalidOperationException("projects.json is empty.");
        var categories = Load<List<CategoryRecord>>(Path.Combine(DataDirectory, "categories.json"))
            ?? throw new InvalidOperationException("categories.json is empty.");
        var parseReport = Load<ParseReport>(Path.Combine(DataDirectory, "parse-report.json"))
            ?? throw new InvalidOperationException("parse-report.json is empty.");

        if (Directory.Exists(OutputDirectory))
        {
            Directory.Delete(OutputDirectory, recursive: true);
        }

        Directory.CreateDirectory(OutputDirectory);
        CopyDirectory(SiteDirectory, OutputDirectory);
        ApplySiteVersion(OutputDirectory, SiteDirectory);
        SiteSeo.Apply(OutputDirectory);

        var outputData = Path.Combine(OutputDirectory, "data");
        Directory.CreateDirectory(outputData);

        foreach (var fileName in PublicDataFiles)
        {
            var source = Path.Combine(DataDirectory, fileName);
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Required catalog file is missing: {source}");
            }

            File.Copy(source, Path.Combine(outputData, fileName), overwrite: true);
        }

        var searchIndex = SearchIndexBuilder.Build(projects, categories);
        WriteJson(Path.Combine(outputData, "search-index.json"), searchIndex);

        var readme = ReadmeGenerator.Generate(projects, categories, parseReport);
        File.WriteAllText(Path.Combine(OutputDirectory, "README.md"), readme, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(outputData, "awesome-dotnet.md"), readme, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var configSource = Path.Combine(SiteDirectory, "staticwebapp.config.json");
        if (File.Exists(configSource))
        {
            File.Copy(configSource, Path.Combine(OutputDirectory, "staticwebapp.config.json"), overwrite: true);
        }
    }

    public static string FindRepoRoot(string startDirectory)
    {
        var current = new DirectoryInfo(startDirectory);
        while (current is not null)
        {
            var dataFile = Path.Combine(current.FullName, "data", "projects.json");
            var siteDir = Path.Combine(current.FullName, "site");
            if (File.Exists(dataFile) && Directory.Exists(siteDir))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException(
            "Could not find the repository root. Run the site builder from the awesome-dotnet.dev checkout.");
    }

    private static T? Load<T>(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Required catalog file is missing: {path}");
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, JsonOptions);
    }

    private static void WriteJson<T>(string path, T value)
    {
        var json = JsonSerializer.Serialize(value, JsonOptions) + Environment.NewLine;
        File.WriteAllText(path, json);
    }

    private static void ApplySiteVersion(string outputDirectory, string siteDirectory)
    {
        var versionPath = Path.Combine(siteDirectory, "version.txt");
        if (!File.Exists(versionPath))
        {
            throw new FileNotFoundException($"Site version file is missing: {versionPath}");
        }

        var version = File.ReadAllText(versionPath).Trim();
        if (string.IsNullOrWhiteSpace(version))
        {
            throw new InvalidOperationException("site/version.txt must contain a site version.");
        }

        foreach (var file in Directory.GetFiles(outputDirectory, "*.html", SearchOption.AllDirectories))
        {
            var html = File.ReadAllText(file);
            var updated = html.Replace(
                "<span data-site-version></span>",
                $"<span data-site-version>{version}</span>",
                StringComparison.Ordinal);
            if (!string.Equals(html, updated, StringComparison.Ordinal))
            {
                File.WriteAllText(file, updated);
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, directory);
            Directory.CreateDirectory(Path.Combine(destination, relative));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }
}
