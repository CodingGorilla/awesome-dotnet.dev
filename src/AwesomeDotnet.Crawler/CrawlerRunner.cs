namespace AwesomeDotnet.Crawler;

public sealed class CrawlerRunner
{
    private readonly CrawlerOptions _options;

    public CrawlerRunner(CrawlerOptions options)
    {
        _options = options;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var runId = started.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        var referenceDate = _options.ResolveReferenceDate(started);
        var cutoff = _options.ResolveCutoff(referenceDate);

        Console.WriteLine($"Run {runId}");
        Console.WriteLine($"Reference date: {referenceDate:yyyy-MM-dd}; activity cutoff: {cutoff:yyyy-MM-dd} (window {_options.WindowDays} days)");

        var readme = await LoadReadmeAsync(cancellationToken);
        var parsed = ReadmeParser.Parse(readme);
        var (projects, parseReport) = CatalogMerger.BuildCatalog(parsed, _options.UpstreamCommit, started);

        var store = new JsonCatalogStore(ResolveDataDirectory());
        var existingProjects = store.LoadProjects();
        var existingRuns = store.LoadRuns();
        var history = store.LoadHistory();
        CatalogMerger.ApplyExistingIdentity(projects, existingProjects);
        CatalogMerger.PreserveSubmittedProjects(projects, existingProjects);

        var previousById = existingProjects.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

        var validationReport = new ValidationReport
        {
            RunId = runId,
            CheckedAt = started.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            ReferenceDate = referenceDate.ToString("yyyy-MM-dd"),
            ActivityCutoff = cutoff.ToString("yyyy-MM-dd")
        };

        if (_options.SkipValidation)
        {
            Console.WriteLine("Skipping network validation.");
            foreach (var project in projects)
            {
                project.Maintenance = MaintenanceStatus.Unknown;
                project.Health.SignalUsed = "skipped";
                project.Health.LastCheckedAt = started.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(_options.GitHubToken))
            {
                Console.WriteLine("Warning: GITHUB_TOKEN is not set. GitHub API calls will use the unauthenticated rate limit.");
            }

            using var http = new HttpFetcher(_options.HttpDelayMs);
            var gitHub = new GitHubApi(http, _options.GitHubToken);
            var cache = await PrefetchGitHubAsync(projects, gitHub, cancellationToken);
            var overrides = SourceOverride.Load(ResolveDataDirectory());
            var validator = new EntryValidator(http, gitHub, cutoff, DateTimeOffset.UtcNow, cache, overrides);

            var index = 0;
            foreach (var project in projects)
            {
                index++;
                Console.WriteLine($"[{index}/{projects.Count}] {project.Name} ({UrlNormalizer.HostKind(project.Url)})");
                await validator.ValidateAsync(project, validationReport, cancellationToken);
            }
        }

        var finished = DateTimeOffset.UtcNow;
        var counts = new RunCounts
        {
            EntriesImported = projects.Count,
            EntriesExcluded = parseReport.ExcludedCount,
            Categories = parseReport.CategoryCount,
            Active = projects.Count(p => p.Maintenance == MaintenanceStatus.Active),
            NoLongerMaintained = projects.Count(p => p.Maintenance == MaintenanceStatus.NoLongerMaintained),
            Unknown = projects.Count(p => p.Maintenance == MaintenanceStatus.Unknown),
            Archived = projects.Count(p => p.Health.RepoArchived == true || p.Status == ListingStatus.Archived),
            ParseProblems = parseReport.Problems.Count,
            ParseRecoveries = parseReport.Recoveries.Count,
            ValidationProblems = validationReport.Problems.Count
        };

        var run = new CrawlerRunRecord
        {
            RunId = runId,
            StartedAt = started.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            FinishedAt = finished.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            UpstreamCommit = _options.UpstreamCommit,
            Trigger = _options.Trigger,
            ReferenceDate = referenceDate.ToString("yyyy-MM-dd"),
            ActivityCutoff = cutoff.ToString("yyyy-MM-dd"),
            WindowDays = _options.WindowDays,
            Counts = counts
        };

        AppendHistory(history, previousById, projects, runId, finished);
        existingRuns.Add(run);

        store.Save(projects, parsed.Categories, existingRuns, history, parseReport, validationReport);

        Console.WriteLine();
        Console.WriteLine("Crawler finished.");
        Console.WriteLine($"Imported: {counts.EntriesImported}");
        Console.WriteLine($"Excluded: {counts.EntriesExcluded}");
        Console.WriteLine($"Active: {counts.Active}");
        Console.WriteLine($"No longer maintained: {counts.NoLongerMaintained}");
        Console.WriteLine($"Unknown: {counts.Unknown}");
        Console.WriteLine($"Archived: {counts.Archived}");
        Console.WriteLine($"Parse problems: {counts.ParseProblems}");
        Console.WriteLine($"Parse recoveries: {counts.ParseRecoveries}");
        Console.WriteLine($"Validation problems: {counts.ValidationProblems}");
        Console.WriteLine($"Wrote catalog to {store.DataDirectory}");
        return 0;
    }

    private async Task<string> LoadReadmeAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_options.ReadmeFile))
        {
            return await File.ReadAllTextAsync(_options.ReadmeFile, cancellationToken);
        }

        using var http = new HttpFetcher(0);
        var fetch = await http.GetAsync(_options.ReadmeUrl, cancellationToken, useCache: false);
        if (!fetch.Success)
        {
            throw new InvalidOperationException($"Could not download upstream README: HTTP {fetch.StatusCode} {fetch.Error}");
        }

        return fetch.Body;
    }

    private async Task<Dictionary<string, GitHubRepoSnapshot>> PrefetchGitHubAsync(
        List<ProjectRecord> projects,
        GitHubApi gitHub,
        CancellationToken cancellationToken)
    {
        var repos = new List<(string Owner, string Repo)>();
        foreach (var project in projects)
        {
            var target = UrlNormalizer.TryParseGitHub(project.Url);
            if (target is { IsOrgOnly: false })
            {
                repos.Add((target.Owner, target.Repo!));
            }
        }

        return await gitHub.GetRepositoriesAsync(repos, _options.GitHubBatchSize, cancellationToken);
    }

    private string ResolveDataDirectory()
    {
        if (Path.IsPathRooted(_options.DataDirectory))
        {
            return _options.DataDirectory;
        }

        var cwd = Directory.GetCurrentDirectory();
        var direct = Path.Combine(cwd, _options.DataDirectory);
        if (Directory.Exists(direct) || File.Exists(Path.Combine(cwd, "AwesomeDotnet.slnx")) || File.Exists(Path.Combine(cwd, "README.md")))
        {
            return direct;
        }

        var probe = cwd;
        for (var i = 0; i < 6; i++)
        {
            if (File.Exists(Path.Combine(probe, "AwesomeDotnet.slnx")) || Directory.Exists(Path.Combine(probe, ".git")))
            {
                return Path.Combine(probe, _options.DataDirectory);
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

    internal static void AppendHistory(
        List<StatusHistoryRecord> history,
        Dictionary<string, ProjectRecord> previousById,
        List<ProjectRecord> projects,
        string runId,
        DateTimeOffset changedAt)
    {
        var stamp = changedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        foreach (var project in projects)
        {
            if (!previousById.TryGetValue(project.Id, out var previous))
            {
                continue;
            }

            MaybeAdd(history, project.Id, runId, stamp, "maintenance", previous.Maintenance, project.Maintenance, "Maintenance status changed between crawler runs.");
            MaybeAdd(history, project.Id, runId, stamp, "status", previous.Status, project.Status, "Listing status changed between crawler runs.");
            MaybeAdd(
                history,
                project.Id,
                runId,
                stamp,
                "repoArchived",
                previous.Health.RepoArchived?.ToString()?.ToLowerInvariant(),
                project.Health.RepoArchived?.ToString()?.ToLowerInvariant(),
                "Archived flag changed between crawler runs.");
        }
    }

    private static void MaybeAdd(
        List<StatusHistoryRecord> history,
        string projectId,
        string runId,
        string changedAt,
        string field,
        string? from,
        string? to,
        string reason)
    {
        if (string.Equals(from, to, StringComparison.Ordinal))
        {
            return;
        }

        history.Add(new StatusHistoryRecord
        {
            ProjectId = projectId,
            RunId = runId,
            ChangedAt = changedAt,
            Field = field,
            From = from,
            To = to,
            Reason = reason
        });
    }
}
