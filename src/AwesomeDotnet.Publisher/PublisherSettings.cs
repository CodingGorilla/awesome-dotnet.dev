namespace AwesomeDotnet.Publisher;

public sealed class PublisherSettings
{
    public string? StorageConnectionString { get; init; }
    public string ContainerName { get; init; } = "submissions";
    public string? LocalDirectory { get; init; }
    public string? ProjectsPath { get; init; }

    public static PublisherSettings FromEnvironment() => new()
    {
        StorageConnectionString = FirstNonEmpty(Environment.GetEnvironmentVariable("SUBMISSIONS_STORAGE_CONNECTION_STRING")),
        ContainerName = FirstNonEmpty(Environment.GetEnvironmentVariable("SUBMISSIONS_CONTAINER_NAME"), "submissions")!,
        LocalDirectory = Environment.GetEnvironmentVariable("SUBMISSIONS_LOCAL_DIRECTORY"),
        ProjectsPath = Environment.GetEnvironmentVariable("CATALOG_PROJECTS_PATH")
    };

    public string ResolveProjectsPath()
    {
        if (!string.IsNullOrWhiteSpace(ProjectsPath) && File.Exists(ProjectsPath))
        {
            return ProjectsPath;
        }

        var cwd = Directory.GetCurrentDirectory();
        var direct = Path.Combine(cwd, "data", "projects.json");
        if (File.Exists(direct))
        {
            return direct;
        }

        var probe = cwd;
        for (var i = 0; i < 6; i++)
        {
            var candidate = Path.Combine(probe, "data", "projects.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            var parent = Directory.GetParent(probe);
            if (parent is null)
            {
                break;
            }

            probe = parent.FullName;
        }

        throw new FileNotFoundException("data/projects.json was not found.");
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
