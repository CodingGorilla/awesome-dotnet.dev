namespace AwesomeDotnet.Crawler;

public sealed class CrawlerOptions
{
    public const string DefaultUpstreamCommit = "dfff3b828881f991142d7b0eb7e574fcc51d7f71";
    public const string DefaultReadmeUrl =
        "https://raw.githubusercontent.com/quozd/awesome-dotnet/dfff3b828881f991142d7b0eb7e574fcc51d7f71/README.md";

    public string DataDirectory { get; set; } = "data";
    public string? ReadmeFile { get; set; }
    public string ReadmeUrl { get; set; } = DefaultReadmeUrl;
    public string UpstreamCommit { get; set; } = DefaultUpstreamCommit;
    public DateOnly? ReferenceDate { get; set; }
    public int WindowDays { get; set; } = 365;
    public string Trigger { get; set; } = "local";
    public string? GitHubToken { get; set; }
    public bool SkipValidation { get; set; }
    public int HttpDelayMs { get; set; } = 350;
    public int GitHubBatchSize { get; set; } = 15;

    public static CrawlerOptions Parse(string[] args)
    {
        var options = new CrawlerOptions
        {
            GitHubToken = FirstNonEmpty(
                Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
                Environment.GetEnvironmentVariable("GH_TOKEN")),
            Trigger = FirstNonEmpty(
                Environment.GetEnvironmentVariable("CRAWLER_TRIGGER"),
                Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true" ? "github-actions" : null,
                "local")!
        };

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string Next(string name)
            {
                if (i + 1 >= args.Length)
                {
                    throw new ArgumentException($"Missing value for {name}.");
                }

                return args[++i];
            }

            switch (arg)
            {
                case "--data-dir":
                    options.DataDirectory = Next(arg);
                    break;
                case "--readme-file":
                    options.ReadmeFile = Next(arg);
                    break;
                case "--readme-url":
                    options.ReadmeUrl = Next(arg);
                    break;
                case "--upstream-commit":
                    options.UpstreamCommit = Next(arg);
                    break;
                case "--reference-date":
                    options.ReferenceDate = DateOnly.Parse(Next(arg));
                    break;
                case "--window-days":
                    options.WindowDays = int.Parse(Next(arg));
                    break;
                case "--trigger":
                    options.Trigger = Next(arg);
                    break;
                case "--skip-validation":
                    options.SkipValidation = true;
                    break;
                case "--http-delay-ms":
                    options.HttpDelayMs = int.Parse(Next(arg));
                    break;
                case "--help":
                case "-h":
                    PrintHelp();
                    Environment.Exit(0);
                    break;
                default:
                    throw new ArgumentException($"Unknown argument: {arg}");
            }
        }

        if (options.WindowDays <= 0)
        {
            throw new ArgumentException("--window-days must be positive.");
        }

        return options;
    }

    public DateOnly ResolveReferenceDate(DateTimeOffset utcNow) =>
        ReferenceDate ?? DateOnly.FromDateTime(utcNow.UtcDateTime);

    public DateOnly ResolveCutoff(DateOnly referenceDate) =>
        referenceDate.AddDays(-WindowDays);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    public static void PrintHelp()
    {
        Console.WriteLine("""
            awesome-dotnet.dev crawler

            Imports the pinned quozd/awesome-dotnet README, validates every entry,
            writes JSON catalog files, and exits.

            Options:
              --data-dir <path>           Output directory (default: data)
              --readme-file <path>        Parse a local README instead of downloading
              --readme-url <url>          Override the pinned README URL
              --upstream-commit <sha>     Recorded upstream commit (default: dfff3b82...)
              --reference-date <yyyy-MM-dd>
                                          Maintenance window end date (default: run date UTC)
              --window-days <n>           Activity window in days (default: 365)
              --trigger <name>            Recorded trigger (default: local or github-actions)
              --skip-validation           Import and write files without network checks
              --http-delay-ms <n>         Delay between requests to the same host (default: 350)
              --help                      Show this help

            Environment:
              GITHUB_TOKEN                GitHub API token (recommended)
              GH_TOKEN                    Fallback GitHub token
            """);
    }
}
