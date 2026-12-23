namespace AwesomeDotnet.Api;

public sealed class SubmissionSettings
{
    public const int DefaultMaxOpen = 3;
    public const int DefaultMaxPerMonth = 10;
    public const int DefaultMinAccountAgeDays = 30;
    public const int DefaultCheckBudgetSeconds = 32;
    public const string DefaultContainerName = "submissions";

    public string? StorageConnectionString { get; init; }
    public string ContainerName { get; init; } = DefaultContainerName;
    public string? LocalDirectory { get; init; }
    public string? GitHubToken { get; init; }
    public int MaxOpen { get; init; } = DefaultMaxOpen;
    public int MaxPerMonth { get; init; } = DefaultMaxPerMonth;
    public int MinAccountAgeDays { get; init; } = DefaultMinAccountAgeDays;
    public int CheckBudgetSeconds { get; init; } = DefaultCheckBudgetSeconds;
    public string? CatalogProjectsPath { get; init; }
    public string? CatalogCategoriesPath { get; init; }
    public bool IsDevelopment { get; init; }

    public static SubmissionSettings FromEnvironment()
    {
        var environment = Environment.GetEnvironmentVariable("AZURE_FUNCTIONS_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Production";

        return new SubmissionSettings
        {
            StorageConnectionString = FirstNonEmpty(
                Environment.GetEnvironmentVariable("SUBMISSIONS_STORAGE_CONNECTION_STRING")),
            ContainerName = FirstNonEmpty(
                Environment.GetEnvironmentVariable("SUBMISSIONS_CONTAINER_NAME"),
                DefaultContainerName)!,
            LocalDirectory = Environment.GetEnvironmentVariable("SUBMISSIONS_LOCAL_DIRECTORY"),
            GitHubToken = Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
            MaxOpen = ReadPositiveInt("SUBMISSION_MAX_OPEN", DefaultMaxOpen),
            MaxPerMonth = ReadPositiveInt("SUBMISSION_MAX_PER_MONTH", DefaultMaxPerMonth),
            MinAccountAgeDays = ReadNonNegativeInt("SUBMISSION_MIN_ACCOUNT_AGE_DAYS", DefaultMinAccountAgeDays),
            CheckBudgetSeconds = ReadPositiveInt("SUBMISSION_CHECK_BUDGET_SECONDS", DefaultCheckBudgetSeconds),
            CatalogProjectsPath = Environment.GetEnvironmentVariable("CATALOG_PROJECTS_PATH"),
            CatalogCategoriesPath = Environment.GetEnvironmentVariable("CATALOG_CATEGORIES_PATH"),
            IsDevelopment = environment.Equals("Development", StringComparison.OrdinalIgnoreCase)
        };
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static int ReadPositiveInt(string name, int fallback)
    {
        var raw = Environment.GetEnvironmentVariable(name);
        return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
    }

    private static int ReadNonNegativeInt(string name, int fallback)
    {
        var raw = Environment.GetEnvironmentVariable(name);
        return int.TryParse(raw, out var value) && value >= 0 ? value : fallback;
    }
}
