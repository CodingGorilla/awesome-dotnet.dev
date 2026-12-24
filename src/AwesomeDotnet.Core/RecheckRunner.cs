namespace AwesomeDotnet.Core;

public sealed class RecheckRunner
{
    private readonly RecheckOptions _options;

    public RecheckRunner(RecheckOptions options)
    {
        _options = options;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var runId = started.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'");
        var referenceDate = _options.ResolveReferenceDate(started);
        var cutoff = _options.ResolveCutoff(referenceDate);
        var dataDirectory = _options.ResolveDataDirectory();
        var store = new CatalogStore(dataDirectory);

        Console.WriteLine($"Recheck {runId}");
        Console.WriteLine($"Reference date: {referenceDate:yyyy-MM-dd}; activity cutoff: {cutoff:yyyy-MM-dd} (window {_options.WindowDays} days)");

        var projects = store.LoadProjects();
        if (projects.Count == 0)
        {
            throw new InvalidOperationException($"No projects found in {store.ProjectsPath}.");
        }

        var originalIds = projects.Select(project => project.Id).ToList();
        var listingById = projects.ToDictionary(project => project.Id, ListingFields.From, StringComparer.OrdinalIgnoreCase);
        var history = store.LoadHistory();
        var previousById = projects.ToDictionary(project => project.Id, ProjectSnapshot.From, StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(_options.GitHubToken))
        {
            Console.WriteLine("Warning: GITHUB_TOKEN is not set. GitHub API calls will use the unauthenticated rate limit.");
        }

        using var http = new HttpFetcher(_options.HttpDelayMs);
        var gitHub = new GitHubApi(http, _options.GitHubToken);
        var cache = await PrefetchGitHubAsync(projects, gitHub, cancellationToken);
        var overrides = SourceOverride.Load(dataDirectory);
        var validator = new EntryValidator(http, gitHub, cutoff, DateTimeOffset.UtcNow, cache, overrides);
        var report = new ValidationReport
        {
            RunId = runId,
            CheckedAt = started.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            ReferenceDate = referenceDate.ToString("yyyy-MM-dd"),
            ActivityCutoff = cutoff.ToString("yyyy-MM-dd")
        };

        var index = 0;
        foreach (var project in projects)
        {
            index++;
            Console.WriteLine($"[{index}/{projects.Count}] {project.Name} ({UrlNormalizer.HostKind(project.Url)})");
            var previous = previousById[project.Id];
            await validator.ValidateAsync(project, report, cancellationToken);
            DeadLinkPolicy.Apply(project, previous, DeadLinkPolicy.Classify(project));
            listingById[project.Id].Restore(project);
        }

        EnsureCatalogUnchanged(originalIds, projects);
        MergeLatestListingFields(store, projects);

        var finished = DateTimeOffset.UtcNow;
        AppendHistory(history, previousById, projects, runId, finished);

        store.SaveProjects(projects);
        store.SaveHistory(history);

        Console.WriteLine();
        Console.WriteLine("Recheck finished.");
        Console.WriteLine($"Projects: {projects.Count}");
        Console.WriteLine($"Active: {projects.Count(p => p.Maintenance == MaintenanceStatus.Active)}");
        Console.WriteLine($"No longer maintained: {projects.Count(p => p.Maintenance == MaintenanceStatus.NoLongerMaintained)}");
        Console.WriteLine($"Unknown: {projects.Count(p => p.Maintenance == MaintenanceStatus.Unknown)}");
        Console.WriteLine($"Archived: {projects.Count(p => p.Health.RepoArchived == true || p.Status == ListingStatus.Archived)}");
        Console.WriteLine($"Dead: {projects.Count(p => p.Status == ListingStatus.Dead)}");
        Console.WriteLine($"Validation problems: {report.Problems.Count}");
        Console.WriteLine($"Wrote {store.ProjectsPath} and {store.HistoryPath}");
        return 0;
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

    internal static void AppendHistory(
        List<StatusHistoryRecord> history,
        Dictionary<string, ProjectSnapshot> previousById,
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

            MaybeAdd(history, project.Id, runId, stamp, "maintenance", previous.Maintenance, project.Maintenance, "Maintenance status changed between recheck runs.");
            MaybeAdd(history, project.Id, runId, stamp, "status", previous.Status, project.Status, "Listing status changed between recheck runs.");
            MaybeAdd(
                history,
                project.Id,
                runId,
                stamp,
                "repoArchived",
                previous.RepoArchived?.ToString()?.ToLowerInvariant(),
                project.Health.RepoArchived?.ToString()?.ToLowerInvariant(),
                "Archived flag changed between recheck runs.");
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

    internal static void MergeLatestListingFields(CatalogStore store, List<ProjectRecord> projects)
    {
        var latest = store.LoadProjects();
        var latestById = latest.ToDictionary(project => project.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var project in projects)
        {
            if (latestById.TryGetValue(project.Id, out var current))
            {
                var urlBeforeMerge = project.Url;
                ListingFields.From(current).Restore(project);
                if (!string.Equals(urlBeforeMerge, project.Url, StringComparison.Ordinal))
                {
                    project.NormalizedRepo = UrlNormalizer.NormalizeRepo(project.Url);
                }
            }
        }
    }

    private static void EnsureCatalogUnchanged(List<string> originalIds, List<ProjectRecord> projects)
    {
        if (projects.Count != originalIds.Count)
        {
            throw new InvalidOperationException("Recheck must not add or remove catalog entries.");
        }

        for (var i = 0; i < originalIds.Count; i++)
        {
            if (!string.Equals(originalIds[i], projects[i].Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Recheck must not add, remove, or reorder catalog entries.");
            }
        }
    }
}
