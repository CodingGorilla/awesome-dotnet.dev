using System.Text.Json;

namespace AwesomeDotnet.Api;

public sealed class CatalogLookup
{
    private readonly SubmissionSettings _settings;
    private readonly Lazy<CatalogSnapshot> _snapshot;

    public CatalogLookup(SubmissionSettings settings)
    {
        _settings = settings;
        _snapshot = new Lazy<CatalogSnapshot>(Load);
    }

    public IReadOnlyList<CatalogCategory> Categories => _snapshot.Value.Categories;
    public IReadOnlyList<CatalogProject> Projects => _snapshot.Value.Projects;

    public bool CategoryExists(string categoryId) =>
        Categories.Any(category => category.Id.Equals(categoryId, StringComparison.Ordinal));

    public CatalogProject? FindById(string projectId) =>
        Projects.FirstOrDefault(project =>
            !string.IsNullOrWhiteSpace(project.Id) &&
            project.Id.Equals(projectId, StringComparison.OrdinalIgnoreCase));

    public CatalogProject? FindDuplicate(string? normalizedRepo, IEnumerable<string> urlKeys, string? nugetPackageId)
    {
        var keys = urlKeys.Where(key => !string.IsNullOrWhiteSpace(key)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var project in Projects)
        {
            if (!string.IsNullOrWhiteSpace(normalizedRepo) &&
                string.Equals(project.NormalizedRepo, normalizedRepo, StringComparison.OrdinalIgnoreCase))
            {
                return project;
            }

            if (!string.IsNullOrWhiteSpace(project.Health?.ResolvedRepo) &&
                string.Equals(project.Health.ResolvedRepo, normalizedRepo, StringComparison.OrdinalIgnoreCase))
            {
                return project;
            }

            foreach (var candidate in new[] { project.Url, project.OriginalUrl, project.Health?.ResolvedUrl })
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                if (keys.Contains(UrlNormalizer.CanonicalUrlKey(candidate)))
                {
                    return project;
                }

                if (!string.IsNullOrWhiteSpace(nugetPackageId))
                {
                    var listedPackage = UrlNormalizer.TryParseNugetPackageId(candidate);
                    if (listedPackage is not null &&
                        listedPackage.Equals(nugetPackageId, StringComparison.OrdinalIgnoreCase))
                    {
                        return project;
                    }
                }
            }
        }

        return null;
    }

    private CatalogSnapshot Load()
    {
        var projectsPath = ResolvePath(_settings.CatalogProjectsPath, "projects.json");
        var categoriesPath = ResolvePath(_settings.CatalogCategoriesPath, "categories.json");

        var projects = JsonSerializer.Deserialize(File.ReadAllText(projectsPath), ApiJsonContext.Default.ListCatalogProject)
            ?? [];
        var categories = JsonSerializer.Deserialize(File.ReadAllText(categoriesPath), ApiJsonContext.Default.ListCatalogCategory)
            ?? [];

        return new CatalogSnapshot(projects, categories);
    }

    private static string ResolvePath(string? configured, string fileName)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "catalog", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "catalog", fileName),
            Path.Combine(Directory.GetCurrentDirectory(), "data", fileName),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "data", fileName))
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"Catalog file {fileName} was not found. Set CATALOG_{fileName.Replace(".json", "").ToUpperInvariant()}_PATH.");
    }

    private sealed record CatalogSnapshot(List<CatalogProject> Projects, List<CatalogCategory> Categories);
}
