namespace AwesomeDotnet.Rechecker;

public sealed class RecheckOptions
{
    public string DataDirectory { get; set; } = "data";
    public DateOnly? ReferenceDate { get; set; }
    public int WindowDays { get; set; } = 365;
    public string? GitHubToken { get; set; }
    public int HttpDelayMs { get; set; } = 350;
    public int GitHubBatchSize { get; set; } = 15;

    public static RecheckOptions Parse(string[] args)
    {
        var options = new RecheckOptions
        {
            GitHubToken = FirstNonEmpty(
                Environment.GetEnvironmentVariable("GITHUB_TOKEN"),
                Environment.GetEnvironmentVariable("GH_TOKEN"))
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
                case "--reference-date":
                    options.ReferenceDate = DateOnly.Parse(Next(arg));
                    break;
                case "--window-days":
                    options.WindowDays = int.Parse(Next(arg));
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

    public string ResolveDataDirectory()
    {
        if (Path.IsPathRooted(DataDirectory))
        {
            return DataDirectory;
        }

        var cwd = Directory.GetCurrentDirectory();
        var direct = Path.Combine(cwd, DataDirectory);
        if (Directory.Exists(direct) || File.Exists(Path.Combine(cwd, "AwesomeDotnet.slnx")))
        {
            return direct;
        }

        var probe = cwd;
        for (var i = 0; i < 6; i++)
        {
            if (File.Exists(Path.Combine(probe, "AwesomeDotnet.slnx")) || Directory.Exists(Path.Combine(probe, ".git")))
            {
                return Path.Combine(probe, DataDirectory);
            }

            var parent = Directory.GetParent(probe);
            if (parent is null)
            {
                break;
            }

            probe = parent.FullName;
        }

        return direct;
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    public static void PrintHelp()
    {
        Console.WriteLine("""
            awesome-dotnet.dev catalog rechecker

            Rechecks every existing project in data/projects.json in place.
            Does not add or remove catalog entries.

            Options:
              --data-dir <path>           Catalog directory (default: data)
              --reference-date <yyyy-MM-dd>
                                          Maintenance window end date (default: run date UTC)
              --window-days <n>           Activity window in days (default: 365)
              --http-delay-ms <n>         Delay between requests to the same host (default: 350)
              --help                      Show this help

            Environment:
              GITHUB_TOKEN                GitHub API token (recommended)
              GH_TOKEN                    Fallback GitHub token
            """);
    }
}
