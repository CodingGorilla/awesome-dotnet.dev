namespace AwesomeDotnet.Api;

public sealed class SubmissionSettings
{
    public const int DefaultMaxOpen = 3;
    public const int DefaultMaxPerMonth = 10;
    public const int DefaultReportMaxOpen = 3;
    public const int DefaultReportMaxPerMonth = 10;
    public const int DefaultMinAccountAgeDays = 30;
    public const int DefaultCheckBudgetSeconds = 32;
    public const int DefaultAiReviewBudgetSeconds = 32;
    public const int DefaultReadmeMaxChars = 8000;
    public const int DefaultStabilityMinScore = 50;
    public const string DefaultContainerName = "submissions";
    public const string DefaultFoundryDeploymentName = "gpt-6-luna";

    public string? StorageConnectionString { get; init; }
    public string ContainerName { get; init; } = DefaultContainerName;
    public string? LocalDirectory { get; init; }
    public string? GitHubToken { get; init; }
    public int MaxOpen { get; init; } = DefaultMaxOpen;
    public int MaxPerMonth { get; init; } = DefaultMaxPerMonth;
    public int ReportMaxOpen { get; init; } = DefaultReportMaxOpen;
    public int ReportMaxPerMonth { get; init; } = DefaultReportMaxPerMonth;
    public int MinAccountAgeDays { get; init; } = DefaultMinAccountAgeDays;
    public int CheckBudgetSeconds { get; init; } = DefaultCheckBudgetSeconds;
    public int AiReviewBudgetSeconds { get; init; } = DefaultAiReviewBudgetSeconds;
    public string? CatalogProjectsPath { get; init; }
    public string? CatalogCategoriesPath { get; init; }
    public string? ListingStandardsPath { get; init; }
    public bool IsDevelopment { get; init; }
    public string? FoundryEndpoint { get; init; }
    public string FoundryDeploymentName { get; init; } = DefaultFoundryDeploymentName;
    public string? FoundryApiKey { get; init; }
    public bool FoundryUseManagedIdentity { get; init; }
    public bool AiReviewShadowMode { get; init; } = true;
    public int AiReadmeMaxChars { get; init; } = DefaultReadmeMaxChars;
    public int AiStabilityMinScore { get; init; } = DefaultStabilityMinScore;
    public IReadOnlyList<string> ReviewerGitHubLogins { get; init; } = [];
    public IReadOnlyList<string> DeniedGitHubLogins { get; init; } = [];
    public IReadOnlyList<string> DeniedUrls { get; init; } = [];

    public bool HasFoundryConfiguration =>
        !string.IsNullOrWhiteSpace(FoundryEndpoint) &&
        !string.IsNullOrWhiteSpace(FoundryDeploymentName) &&
        (FoundryUseManagedIdentity || !string.IsNullOrWhiteSpace(FoundryApiKey));

    public string MissingFoundryConfigurationReason()
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(FoundryEndpoint))
        {
            missing.Add("FOUNDRY_ENDPOINT");
        }

        if (string.IsNullOrWhiteSpace(FoundryDeploymentName))
        {
            missing.Add("FOUNDRY_DEPLOYMENT_NAME");
        }

        if (!FoundryUseManagedIdentity && string.IsNullOrWhiteSpace(FoundryApiKey))
        {
            missing.Add("FOUNDRY_API_KEY or FOUNDRY_USE_MANAGED_IDENTITY");
        }

        return missing.Count == 0
            ? "Foundry configuration is incomplete."
            : "Missing AI review configuration: " + string.Join(", ", missing) + ".";
    }

    public bool IsReviewer(string login) =>
        ReviewerGitHubLogins.Any(item => item.Equals(login, StringComparison.OrdinalIgnoreCase));

    public bool IsDeniedSubmitter(string login) =>
        SubmissionDenyList.IsDeniedLogin(login, DeniedGitHubLogins);

    public bool IsDeniedUrl(string? url) =>
        SubmissionDenyList.MatchesAny(url, DeniedUrls);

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
            ReportMaxOpen = ReadPositiveInt("REPORT_MAX_OPEN", DefaultReportMaxOpen),
            ReportMaxPerMonth = ReadPositiveInt("REPORT_MAX_PER_MONTH", DefaultReportMaxPerMonth),
            MinAccountAgeDays = ReadNonNegativeInt("SUBMISSION_MIN_ACCOUNT_AGE_DAYS", DefaultMinAccountAgeDays),
            CheckBudgetSeconds = ReadPositiveInt("SUBMISSION_CHECK_BUDGET_SECONDS", DefaultCheckBudgetSeconds),
            AiReviewBudgetSeconds = ReadPositiveInt("AI_REVIEW_BUDGET_SECONDS", DefaultAiReviewBudgetSeconds),
            CatalogProjectsPath = Environment.GetEnvironmentVariable("CATALOG_PROJECTS_PATH"),
            CatalogCategoriesPath = Environment.GetEnvironmentVariable("CATALOG_CATEGORIES_PATH"),
            ListingStandardsPath = Environment.GetEnvironmentVariable("LISTING_STANDARDS_PATH"),
            IsDevelopment = environment.Equals("Development", StringComparison.OrdinalIgnoreCase),
            FoundryEndpoint = FirstNonEmpty(Environment.GetEnvironmentVariable("FOUNDRY_ENDPOINT")),
            FoundryDeploymentName = FirstNonEmpty(
                Environment.GetEnvironmentVariable("FOUNDRY_DEPLOYMENT_NAME"),
                DefaultFoundryDeploymentName)!,
            FoundryApiKey = FirstNonEmpty(Environment.GetEnvironmentVariable("FOUNDRY_API_KEY")),
            FoundryUseManagedIdentity = ReadBool("FOUNDRY_USE_MANAGED_IDENTITY", false),
            AiReviewShadowMode = ReadBool("AI_REVIEW_SHADOW_MODE", true),
            AiReadmeMaxChars = ReadPositiveInt("AI_README_MAX_CHARS", DefaultReadmeMaxChars),
            AiStabilityMinScore = ReadNonNegativeInt("AI_STABILITY_MIN_SCORE", DefaultStabilityMinScore),
            ReviewerGitHubLogins = ReadList("REVIEWER_GITHUB_LOGINS"),
            DeniedGitHubLogins = ReadList("SUBMISSION_DENIED_GITHUB_LOGINS"),
            DeniedUrls = ReadList("SUBMISSION_DENIED_URLS")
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

    private static bool ReadBool(string name, bool fallback)
    {
        var raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1" ||
            raw.Equals("yes", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw == "0" ||
            raw.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return fallback;
    }

    private static IReadOnlyList<string> ReadList(string name)
    {
        var raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
