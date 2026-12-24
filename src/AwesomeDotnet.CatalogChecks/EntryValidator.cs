using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AwesomeDotnet.CatalogChecks;

public sealed partial class EntryValidator
{
    private readonly HttpFetcher _http;
    private readonly GitHubApi _gitHub;
    private readonly DateOnly _cutoff;
    private readonly DateTimeOffset _checkedAt;
    private readonly Dictionary<string, GitHubRepoSnapshot> _gitHubCache;
    private readonly Dictionary<string, SourceOverride> _overrides;

    public EntryValidator(
        HttpFetcher http,
        GitHubApi gitHub,
        DateOnly cutoff,
        DateTimeOffset checkedAt,
        Dictionary<string, GitHubRepoSnapshot> gitHubCache,
        IEnumerable<SourceOverride>? overrides = null)
    {
        _http = http;
        _gitHub = gitHub;
        _cutoff = cutoff;
        _checkedAt = checkedAt;
        _gitHubCache = gitHubCache;
        _overrides = (overrides ?? []).ToDictionary(o => o.ProjectId, StringComparer.OrdinalIgnoreCase);
    }

    public async Task ValidateAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        project.Health.LastCheckedAt = _checkedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var kind = UrlNormalizer.HostKind(project.Url);

        try
        {
            switch (kind)
            {
                case "github":
                    await ValidateGitHubUrlAsync(project, report, cancellationToken);
                    break;
                case "github.io":
                    await ValidateGitHubIoAsync(project, report, cancellationToken);
                    break;
                case "gitlab":
                    await ValidateGitLabAsync(project, report, cancellationToken);
                    break;
                case "bitbucket":
                    await ValidateBitbucketAsync(project, report, cancellationToken);
                    break;
                case "sourceforge":
                    await ValidateSourceForgeAsync(project, report, cancellationToken);
                    break;
                case "vs-marketplace":
                    await ValidateMarketplaceAsync(project, report, cancellationToken);
                    break;
                default:
                    await ValidateWebsiteAsync(project, report, cancellationToken);
                    break;
            }
        }
        catch (Exception ex)
        {
            project.Maintenance = MaintenanceStatus.Unknown;
            project.Health.SignalUsed = "error";
            project.Health.Notes = ex.Message;
            project.Health.ConsecutiveFailures++;
            report.Problems.Add(new ValidationIssue
            {
                ProjectId = project.Id,
                Name = project.Name,
                Url = project.Url,
                Message = ex.Message
            });
        }

        if (kind != "github")
        {
            report.NonGitHub.Add(new NonGitHubResolution
            {
                ProjectId = project.Id,
                Name = project.Name,
                Url = project.Url,
                HostKind = kind,
                ResolvedRepo = project.Health.ResolvedRepo ?? project.NormalizedRepo,
                SignalUsed = project.Health.SignalUsed,
                SignalDate = project.Health.SignalDate,
                Maintenance = project.Maintenance,
                Notes = project.Health.Notes
            });
        }
    }

    private async Task ValidateGitHubUrlAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        var target = UrlNormalizer.TryParseGitHub(project.Url);
        if (target is null)
        {
            await ValidateWebsiteAsync(project, report, cancellationToken);
            return;
        }

        if (target.IsOrgOnly)
        {
            var resolved = await _gitHub.ResolveOrgOrUserAsync(target.Owner, project.Name, cancellationToken);
            if (resolved.IsOrgOnly)
            {
                var page = await _http.HeadOrGetAsync(project.Url, cancellationToken);
                project.Health.HttpStatus = page.StatusCode;
                project.Health.ResolvedUrl = page.FinalUrl;
                project.Health.SignalUsed = "github-org";
                project.Health.Notes = $"GitHub organization or user URL; no matching repository could be resolved ({resolved.PathSuffix}).";
                project.Maintenance = MaintenanceStatus.Unknown;
                project.NormalizedRepo = target.NormalizedRepo;
                report.Problems.Add(Problem(project, project.Health.Notes));
                return;
            }

            project.Health.Notes = $"Resolved GitHub organization URL to {resolved.Owner}/{resolved.Repo}.";
            project.Health.ResolvedRepo = resolved.NormalizedRepo;
            target = resolved;
        }

        await ApplyGitHubRepoAsync(project, target.Owner, target.Repo!, "github-repo", cancellationToken);
        if (project.Maintenance == MaintenanceStatus.Unknown)
        {
            await TryNuGetByProjectNameAsync(project, cancellationToken);
        }
    }

    private async Task ValidateGitHubIoAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        var page = await FetchPageAsync(project.Url, cancellationToken);
        project.Health.HttpStatus = page.StatusCode;
        project.Health.ResolvedUrl = page.FinalUrl;

        var candidates = new List<string>();
        if (page.Success)
        {
            candidates.AddRange(ExtractGitHubRepos(page.Body, project.Name));
        }

        var pattern = UrlNormalizer.TryGitHubIoRepo(project.Url);
        if (pattern is not null)
        {
            candidates.Add(pattern);
            var owner = pattern.Split('/')[0];
            candidates.Add($"{owner}/{owner}");
            candidates.Add($"{owner}/{UrlNormalizer.Slugify(project.Name)}");
        }

        var chosen = await ChooseExistingRepoAsync(candidates, project.Name, cancellationToken);
        if (chosen is null && pattern is not null)
        {
            var parts = pattern.Split('/');
            var patternSnapshot = await GetGitHubSnapshotAsync(parts[0], parts[1], cancellationToken);
            if (patternSnapshot.Found)
            {
                chosen = patternSnapshot;
            }
        }

        if (chosen is null && page.Success)
        {
            chosen = await ChooseExistingRepoAsync(
                ExtractGitHubRepos(page.Body, project.Name),
                project.Name,
                cancellationToken,
                minimumScore: 25);
        }

        if (chosen is not null)
        {
            project.Health.ResolvedRepo = chosen.NormalizedRepo;
            project.Health.Notes = $"Resolved github.io page to {chosen.Owner}/{chosen.Repo}.";
            ApplyGitHubSnapshot(project, chosen, "github.io-source-repo");
            return;
        }

        project.Health.Notes = "No source repository found for github.io page; treated as a website.";
        await ValidateWebsiteAsync(project, report, cancellationToken, pageAlreadyFetched: page);
    }

    private async Task ValidateGitLabAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(project.Url, UriKind.Absolute, out var uri))
        {
            MarkUnknown(project, "gitlab", "Could not parse GitLab URL.");
            return;
        }

        var path = uri.AbsolutePath.Trim('/');
        var encoded = Uri.EscapeDataString(path);
        var meta = await _http.GetAsync($"https://gitlab.com/api/v4/projects/{encoded}", cancellationToken);
        project.Health.HttpStatus = meta.StatusCode;
        if (!meta.Success)
        {
            var page = await _http.HeadOrGetAsync(project.Url, cancellationToken);
            project.Health.HttpStatus = page.StatusCode;
            MarkUnknown(project, "gitlab", meta.Error ?? $"GitLab API HTTP {meta.StatusCode}");
            report.Problems.Add(Problem(project, project.Health.Notes!));
            return;
        }

        using var doc = JsonDocument.Parse(meta.Body);
        var root = doc.RootElement;
        var archived = root.TryGetProperty("archived", out var arch) && arch.ValueKind == JsonValueKind.True;
        project.Health.RepoArchived = archived;
        project.NormalizedRepo = UrlNormalizer.NormalizeRepo(project.Url);

        DateTimeOffset? lastCommit = null;
        var commits = await _http.GetAsync($"https://gitlab.com/api/v4/projects/{encoded}/repository/commits?per_page=1", cancellationToken);
        if (commits.Success)
        {
            using var commitDoc = JsonDocument.Parse(commits.Body);
            if (commitDoc.RootElement.ValueKind == JsonValueKind.Array && commitDoc.RootElement.GetArrayLength() > 0 &&
                commitDoc.RootElement[0].TryGetProperty("committed_date", out var committed) &&
                DateTimeOffset.TryParse(committed.GetString(), out var parsed))
            {
                lastCommit = parsed;
            }
        }

        DateTimeOffset? lastIssue = await LatestGitLabDateAsync($"https://gitlab.com/api/v4/projects/{encoded}/issues?order_by=updated_at&sort=desc&per_page=1", cancellationToken);
        DateTimeOffset? lastMr = await LatestGitLabDateAsync($"https://gitlab.com/api/v4/projects/{encoded}/merge_requests?order_by=updated_at&sort=desc&per_page=1", cancellationToken);
        var lastDiscussion = MaintenanceEvaluator.Max(lastIssue, lastMr);

        project.Health.LastCommitAt = MaintenanceEvaluator.Format(lastCommit);
        project.Health.LastIssueOrPrActivityAt = MaintenanceEvaluator.Format(lastDiscussion);
        var signalDate = MaintenanceEvaluator.Max(lastCommit, lastDiscussion);
        project.Health.SignalUsed = lastDiscussion is null ? "gitlab-commit" : "gitlab-commit-or-issue-mr";
        project.Health.SignalDate = MaintenanceEvaluator.Format(signalDate);
        project.Maintenance = MaintenanceEvaluator.EvaluateGitHub(lastCommit, lastDiscussion, _cutoff, querySucceeded: true);
        if (archived)
        {
            project.Status = ListingStatus.Archived;
        }
    }

    private async Task ValidateBitbucketAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        var normalized = UrlNormalizer.NormalizeRepo(project.Url);
        if (normalized is null || !normalized.StartsWith("bitbucket:", StringComparison.Ordinal))
        {
            MarkUnknown(project, "bitbucket", "Could not parse Bitbucket URL.");
            return;
        }

        var full = normalized["bitbucket:".Length..];
        var meta = await _http.GetAsync($"https://api.bitbucket.org/2.0/repositories/{full}", cancellationToken);
        project.Health.HttpStatus = meta.StatusCode;
        if (!meta.Success)
        {
            MarkUnknown(project, "bitbucket", meta.Error ?? $"Bitbucket API HTTP {meta.StatusCode}");
            report.Problems.Add(Problem(project, project.Health.Notes!));
            return;
        }

        project.NormalizedRepo = normalized;
        DateTimeOffset? lastCommit = null;
        var commits = await _http.GetAsync($"https://api.bitbucket.org/2.0/repositories/{full}/commits?pagelen=1", cancellationToken);
        if (commits.Success)
        {
            using var commitDoc = JsonDocument.Parse(commits.Body);
            if (commitDoc.RootElement.TryGetProperty("values", out var values) &&
                values.ValueKind == JsonValueKind.Array &&
                values.GetArrayLength() > 0 &&
                values[0].TryGetProperty("date", out var dateEl) &&
                DateTimeOffset.TryParse(dateEl.GetString(), out var parsed))
            {
                lastCommit = parsed;
            }
        }

        DateTimeOffset? lastIssue = await LatestBitbucketDateAsync($"https://api.bitbucket.org/2.0/repositories/{full}/issues?sort=-updated_on&pagelen=1", "updated_on", cancellationToken);
        DateTimeOffset? lastPr = await LatestBitbucketDateAsync($"https://api.bitbucket.org/2.0/repositories/{full}/pullrequests?state=OPEN,MERGED,DECLINED,SUPERSEDED&sort=-updated_on&pagelen=1", "updated_on", cancellationToken);
        var lastDiscussion = MaintenanceEvaluator.Max(lastIssue, lastPr);

        project.Health.LastCommitAt = MaintenanceEvaluator.Format(lastCommit);
        project.Health.LastIssueOrPrActivityAt = MaintenanceEvaluator.Format(lastDiscussion);
        var signalDate = MaintenanceEvaluator.Max(lastCommit, lastDiscussion);
        project.Health.SignalUsed = lastDiscussion is null ? "bitbucket-commit" : "bitbucket-commit-or-issue-pr";
        project.Health.SignalDate = MaintenanceEvaluator.Format(signalDate);
        project.Maintenance = MaintenanceEvaluator.EvaluateGitHub(lastCommit, lastDiscussion, _cutoff, querySucceeded: lastCommit is not null || lastDiscussion is not null);
        if (project.Maintenance == MaintenanceStatus.Unknown)
        {
            project.Health.Notes = "Bitbucket repository responded, but no commit or issue/PR date was available.";
        }
    }

    private async Task ValidateSourceForgeAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(project.Url, UriKind.Absolute, out var uri))
        {
            MarkUnknown(project, "sourceforge", "Could not parse SourceForge URL.");
            return;
        }

        var shortname = UrlNormalizer.TrySourceForgeProject(uri);
        if (shortname is null)
        {
            await ValidateWebsiteAsync(project, report, cancellationToken);
            return;
        }

        project.NormalizedRepo = "sourceforge:" + shortname.ToLowerInvariant();
        var page = await _http.HeadOrGetAsync(project.Url, cancellationToken);
        project.Health.HttpStatus = page.StatusCode;
        project.Health.ResolvedUrl = page.FinalUrl;

        DateTimeOffset? latestFile = null;
        var filesRss = await _http.GetAsync($"https://sourceforge.net/projects/{Uri.EscapeDataString(shortname)}/rss?path=/", cancellationToken);
        if (filesRss.Success)
        {
            latestFile = LatestRssDate(filesRss.Body);
        }

        DateTimeOffset? latestCommit = null;
        foreach (var feed in new[]
                 {
                     $"https://sourceforge.net/p/{Uri.EscapeDataString(shortname)}/code/feed",
                     $"https://sourceforge.net/p/{Uri.EscapeDataString(shortname)}/code/ci/master/log/?feed=rss"
                 })
        {
            var rss = await _http.GetAsync(feed, cancellationToken);
            if (rss.Success)
            {
                latestCommit = LatestRssDate(rss.Body);
                if (latestCommit is not null)
                {
                    break;
                }
            }
        }

        if (latestCommit is null)
        {
            var activity = await _http.GetAsync($"https://sourceforge.net/rest/p/{Uri.EscapeDataString(shortname)}/activity", cancellationToken);
            if (activity.Success)
            {
                latestCommit = LatestSourceForgeActivity(activity.Body);
            }
        }

        var newest = MaintenanceEvaluator.Max(latestFile, latestCommit);
        project.Health.LastReleaseAt = MaintenanceEvaluator.Format(latestFile);
        project.Health.LastCommitAt = MaintenanceEvaluator.Format(latestCommit);
        project.Health.SignalUsed = newest is null
            ? "sourceforge"
            : latestFile is not null && (latestCommit is null || latestFile >= latestCommit)
                ? "sourceforge-file-release"
                : "sourceforge-code-commit";
        project.Health.SignalDate = MaintenanceEvaluator.Format(newest);
        project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(newest, _cutoff, newest is not null);
        if (newest is null)
        {
            project.Health.Notes = "SourceForge project found, but no file release or code commit date was available.";
            report.Problems.Add(Problem(project, project.Health.Notes));
        }
    }

    private async Task ValidateMarketplaceAsync(ProjectRecord project, ValidationReport report, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(project.Url, UriKind.Absolute, out var uri))
        {
            MarkUnknown(project, "vs-marketplace", "Could not parse Marketplace URL.");
            return;
        }

        var itemName = GetQueryValue(uri.Query, "itemName");
        if (string.IsNullOrWhiteSpace(itemName))
        {
            await ValidateWebsiteAsync(project, report, cancellationToken);
            return;
        }

        var payload = JsonSerializer.Serialize(new
        {
            filters = new[]
            {
                new { criteria = new[] { new { filterType = 7, value = itemName } } }
            },
            flags = 914
        });
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        var fetch = await _http.SendAsync(
            HttpMethod.Post,
            "https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery",
            content,
            new Dictionary<string, string>
            {
                ["Accept"] = "application/json;api-version=3.0-preview.1"
            },
            cancellationToken);

        project.Health.HttpStatus = fetch.StatusCode;
        if (!fetch.Success)
        {
            await ValidateWebsiteAsync(project, report, cancellationToken);
            return;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (!doc.RootElement.TryGetProperty("results", out var results) ||
            results.GetArrayLength() == 0 ||
            !results[0].TryGetProperty("extensions", out var extensions) ||
            extensions.GetArrayLength() == 0)
        {
            MarkUnknown(project, "vs-marketplace", "Marketplace listing was not found.");
            report.Problems.Add(Problem(project, project.Health.Notes!));
            return;
        }

        var extension = extensions[0];
        string? sourceRepo = FindMarketplaceSourceRepo(extension);
        if (sourceRepo is not null)
        {
            var parts = sourceRepo.Split('/');
            var snapshot = await GetGitHubSnapshotAsync(parts[0], parts[1], cancellationToken);
            if (snapshot.Found)
            {
                project.Health.ResolvedRepo = snapshot.NormalizedRepo;
                project.Health.Notes = $"Marketplace listing links to {snapshot.Owner}/{snapshot.Repo}.";
                ApplyGitHubSnapshot(project, snapshot, "vs-marketplace-source-repo");
                return;
            }
        }

        DateTimeOffset? lastUpdated = null;
        if (extension.TryGetProperty("lastUpdated", out var updated) &&
            DateTimeOffset.TryParse(updated.GetString(), out var parsed))
        {
            lastUpdated = parsed;
        }

        project.Health.SignalUsed = "vs-marketplace-last-updated";
        project.Health.SignalDate = MaintenanceEvaluator.Format(lastUpdated);
        project.Health.LastReleaseAt = project.Health.SignalDate;
        project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(lastUpdated, _cutoff, lastUpdated is not null);
        if (lastUpdated is null)
        {
            project.Health.Notes = "Marketplace listing had no last-updated date.";
        }
    }

    private async Task ValidateWebsiteAsync(
        ProjectRecord project,
        ValidationReport report,
        CancellationToken cancellationToken,
        FetchResult? pageAlreadyFetched = null)
    {
        if (_overrides.TryGetValue(project.Id, out var sourceOverride))
        {
            if (!string.IsNullOrWhiteSpace(sourceOverride.GitHubRepo))
            {
                var parts = sourceOverride.GitHubRepo.Split('/');
                if (parts.Length == 2)
                {
                    var snapshot = await GetGitHubSnapshotAsync(parts[0], parts[1], cancellationToken);
                    if (snapshot.Found)
                    {
                        project.Health.ResolvedRepo = snapshot.NormalizedRepo;
                        project.Health.Notes = sourceOverride.Reason ?? $"Used source override {snapshot.Owner}/{snapshot.Repo}.";
                        ApplyGitHubSnapshot(project, snapshot, "source-override");
                        return;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(sourceOverride.ReleaseNotesUrl))
            {
                var notes = await _http.GetAsync(sourceOverride.ReleaseNotesUrl, cancellationToken);
                var releaseDate = notes.Success ? ExtractNewestDate(notes.Body, changelogContextOnly: false) : null;
                if (releaseDate is not null)
                {
                    project.Health.HttpStatus = notes.StatusCode;
                    project.Health.ResolvedUrl = notes.FinalUrl;
                    project.Health.SignalUsed = "source-override-release-notes";
                    project.Health.SignalDate = MaintenanceEvaluator.Format(releaseDate);
                    project.Health.LastReleaseAt = project.Health.SignalDate;
                    project.Health.Notes = sourceOverride.Reason;
                    project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(releaseDate, _cutoff, true);
                    return;
                }
            }
        }

        var page = pageAlreadyFetched ?? await FetchPageAsync(project.Url, cancellationToken);
        project.Health.HttpStatus = page.StatusCode;
        project.Health.ResolvedUrl = page.FinalUrl;
        var blocked = page.StatusCode is 401 or 403 or 405 or 429;
        if (!page.Success && !blocked && page.StatusCode is 404 or 410 &&
            Uri.TryCreate(project.Url, UriKind.Absolute, out var listed))
        {
            var listedStatus = page.StatusCode;
            var origin = $"{listed.Scheme}://{listed.Authority}/";
            var home = await FetchPageAsync(origin, cancellationToken);
            if (home.Success)
            {
                page = home;
                project.Health.HttpStatus = home.StatusCode;
                project.Health.ResolvedUrl = home.FinalUrl;
                project.Health.Notes = $"Listed URL returned HTTP {listedStatus}; continued from {origin}.";
            }
        }

        blocked = page.StatusCode is 401 or 403 or 405 or 429;
        if (!page.Success && !blocked)
        {
            project.Health.ConsecutiveFailures++;
            MarkUnknown(project, "website-http", page.Error ?? $"Link check failed with HTTP {page.StatusCode}.");
            if (page.StatusCode is 404 or 410)
            {
                project.Status = ListingStatus.Dead;
            }

            report.Problems.Add(Problem(project, project.Health.Notes!));
            return;
        }

        if (page.Success)
        {
            project.Health.ConsecutiveFailures = 0;
        }

        var githubRepos = page.Success ? ExtractGitHubRepos(page.Body, project.Name) : [];
        if (page.Success)
        {
            githubRepos.AddRange(await ExtractGitHubReposFromScriptsAsync(page.FinalUrl, page.Body, project.Name, cancellationToken));
        }

        var chosen = await ChooseExistingRepoAsync(githubRepos, project.Name, cancellationToken, projectUrl: project.Url);
        if (chosen is not null)
        {
            project.Health.ResolvedRepo = chosen.NormalizedRepo;
            project.NormalizedRepo ??= chosen.NormalizedRepo;
            project.Health.Notes = $"Website links to GitHub repository {chosen.Owner}/{chosen.Repo}.";
            ApplyGitHubSnapshot(project, chosen, "website-github-repo");
            return;
        }

        var nugetId = (page.Success ? ExtractNuGetPackage(page.Body) : null)
                      ?? await SearchNuGetAsync(project.Name, project.Url, cancellationToken);
        if (nugetId is not null)
        {
            var published = await LatestNuGetPublishAsync(nugetId, cancellationToken);
            if (published is not null)
            {
                project.Health.SignalUsed = "nuget-publish";
                project.Health.SignalDate = MaintenanceEvaluator.Format(published);
                project.Health.LastReleaseAt = project.Health.SignalDate;
                project.Health.Notes = $"Used NuGet package '{nugetId}' publish date.";
                project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(published, _cutoff, true);
                return;
            }
        }

        if (page.Success)
        {
            var changelogDate = await FindChangelogDateAsync(page.FinalUrl, page.Body, cancellationToken);
            changelogDate = MaintenanceEvaluator.Max(changelogDate, ExtractReleaseDate(page.Body));
            if (changelogDate is not null)
            {
                project.Health.SignalUsed = "changelog";
                project.Health.SignalDate = MaintenanceEvaluator.Format(changelogDate);
                project.Health.LastReleaseAt = project.Health.SignalDate;
                project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(changelogDate, _cutoff, true);
                return;
            }
        }

        if (blocked)
        {
            MarkUnknown(project, "website-http", $"Link returned HTTP {page.StatusCode} (likely bot blocking), and no NuGet or changelog date was found.");
            report.Problems.Add(Problem(project, project.Health.Notes!));
            return;
        }

        MarkUnknown(project, "website", "Link works, but no GitHub repo, NuGet publish date, or changelog date was found.");
    }

    private async Task TryNuGetByProjectNameAsync(ProjectRecord project, CancellationToken cancellationToken)
    {
        var nugetId = await SearchNuGetAsync(project.Name, project.Url, cancellationToken);
        if (nugetId is null)
        {
            return;
        }

        var published = await LatestNuGetPublishAsync(nugetId, cancellationToken);
        if (published is null)
        {
            return;
        }

        project.Health.SignalUsed = "nuget-publish";
        project.Health.SignalDate = MaintenanceEvaluator.Format(published);
        project.Health.LastReleaseAt = project.Health.SignalDate;
        project.Health.Notes = $"GitHub repository was unavailable; used NuGet package '{nugetId}' publish date.";
        project.Maintenance = MaintenanceEvaluator.EvaluateSingleSignal(published, _cutoff, true);
    }

    private async Task<List<string>> ExtractGitHubReposFromScriptsAsync(
        string pageUrl,
        string html,
        string projectName,
        CancellationToken cancellationToken)
    {
        var repos = new List<string>();
        var scripts = ScriptSrc().Matches(html)
            .Select(m => m.Groups[1].Value)
            .Select(src => Uri.TryCreate(pageUrl, UriKind.Absolute, out var bas) && Uri.TryCreate(bas, src, out var combined) ? combined.ToString() : null)
            .Where(src => src is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2);
        foreach (var script in scripts)
        {
            var fetch = await _http.GetAsync(script!, cancellationToken);
            if (fetch.Success)
            {
                repos.AddRange(ExtractGitHubRepos(fetch.Body, projectName));
            }
        }

        return repos;
    }

    private async Task<FetchResult> FetchPageAsync(string url, CancellationToken cancellationToken)
    {
        var page = await _http.GetAsync(url, cancellationToken);
        if (!page.Success)
        {
            return page;
        }

        var redirect = HtmlRedirect().Match(page.Body);
        if (!redirect.Success)
        {
            return page;
        }

        var target = redirect.Groups[1].Success
            ? redirect.Groups[1].Value
            : redirect.Groups[2].Value;
        if (Uri.TryCreate(page.FinalUrl, UriKind.Absolute, out var bas) &&
            Uri.TryCreate(bas, target, out var combined) &&
            (combined.Scheme == Uri.UriSchemeHttp || combined.Scheme == Uri.UriSchemeHttps))
        {
            var next = await _http.GetAsync(combined.ToString(), cancellationToken);
            return next.Success ? next : page;
        }

        return page;
    }

    private async Task<GitHubRepoSnapshot?> ChooseExistingRepoAsync(
        IEnumerable<string> candidates,
        string projectName,
        CancellationToken cancellationToken,
        int minimumScore = 50,
        string? projectUrl = null)
    {
        var ranked = new List<(GitHubRepoSnapshot Snapshot, int Score)>();
        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var parts = candidate.Split('/');
            if (parts.Length != 2)
            {
                continue;
            }

            var snapshot = await GetGitHubSnapshotAsync(parts[0], parts[1], cancellationToken);
            if (!snapshot.Found)
            {
                continue;
            }

            var score = NameMatcher.ScoreRepo(projectName, snapshot.Owner, snapshot.Repo);
            if (projectUrl is not null && UrlNormalizer.HomepageMatches(snapshot.HomepageUrl, projectUrl))
            {
                score = Math.Max(score, 100);
            }

            if (snapshot.Repo.EndsWith(".github.io", StringComparison.OrdinalIgnoreCase))
            {
                score -= 40;
            }

            ranked.Add((snapshot, score));
        }

        var best = ranked
            .Where(x => x.Score >= minimumScore)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Snapshot.Repo.Contains("vscode", StringComparison.OrdinalIgnoreCase) ||
                                   x.Snapshot.Repo.Contains("fsharp", StringComparison.OrdinalIgnoreCase) ||
                                   x.Snapshot.Repo.Contains("csharp", StringComparison.OrdinalIgnoreCase) ||
                                   x.Snapshot.Repo.Contains("server", StringComparison.OrdinalIgnoreCase))
            .ThenBy(x => x.Snapshot.Repo.Length)
            .FirstOrDefault();
        if (best.Snapshot is not null)
        {
            return best.Snapshot;
        }

        var otherLanguage = ranked.Any(x =>
            x.Snapshot.Repo.Contains("java", StringComparison.OrdinalIgnoreCase) ||
            x.Snapshot.Repo.Contains("kotlin", StringComparison.OrdinalIgnoreCase) ||
            x.Snapshot.Repo.Contains("python", StringComparison.OrdinalIgnoreCase));
        if (otherLanguage)
        {
            var csharp = ranked
                .Where(x => x.Snapshot.Repo.Contains("csharp", StringComparison.OrdinalIgnoreCase) ||
                            x.Snapshot.Repo.Contains("dotnet", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Score)
                .FirstOrDefault();
            if (csharp.Snapshot is not null)
            {
                return csharp.Snapshot;
            }
        }

        if (ranked.Count == 1 &&
            ranked[0].Score >= 50 &&
            !NameMatcher.LooksLikeAuxiliaryRepo(ranked[0].Snapshot.Repo, projectName))
        {
            return ranked[0].Snapshot;
        }

        return null;
    }

    private async Task ApplyGitHubRepoAsync(
        ProjectRecord project,
        string owner,
        string repo,
        string signal,
        CancellationToken cancellationToken)
    {
        var snapshot = await GetGitHubSnapshotAsync(owner, repo, cancellationToken);
        ApplyGitHubSnapshot(project, snapshot, signal);
        if (!snapshot.Found)
        {
            project.Health.Notes = snapshot.Error;
        }
    }

    private void ApplyGitHubSnapshot(ProjectRecord project, GitHubRepoSnapshot snapshot, string signal)
    {
        project.NormalizedRepo = snapshot.Found ? snapshot.NormalizedRepo : project.NormalizedRepo ?? snapshot.NormalizedRepo;
        project.Health.ResolvedRepo = snapshot.Found ? snapshot.NormalizedRepo : project.Health.ResolvedRepo;
        project.Health.RepoArchived = snapshot.Found ? snapshot.Archived : null;
        project.Health.LastCommitAt = MaintenanceEvaluator.Format(snapshot.LastCommitAt);
        project.Health.LastIssueOrPrActivityAt = MaintenanceEvaluator.Format(snapshot.LastIssueOrPrActivityAt);
        project.Health.License = snapshot.License;
        project.Health.ResolvedUrl = snapshot.HtmlUrl ?? project.Health.ResolvedUrl;
        project.Health.SignalUsed = signal;
        var signalDate = MaintenanceEvaluator.Max(snapshot.LastCommitAt, snapshot.LastIssueOrPrActivityAt);
        project.Health.SignalDate = MaintenanceEvaluator.Format(signalDate);
        project.Maintenance = MaintenanceEvaluator.EvaluateGitHub(
            snapshot.LastCommitAt,
            snapshot.LastIssueOrPrActivityAt,
            _cutoff,
            snapshot.QuerySucceeded && snapshot.Found);

        if (!snapshot.Found)
        {
            project.Maintenance = MaintenanceStatus.Unknown;
            project.Health.SignalUsed = signal + "-missing";
        }

        if (snapshot.Found && snapshot.Archived)
        {
            project.Status = ListingStatus.Archived;
        }
        else if (project.Status == ListingStatus.Archived && snapshot.Found && !snapshot.Archived)
        {
            project.Status = ListingStatus.Listed;
        }
    }

    private async Task<GitHubRepoSnapshot> GetGitHubSnapshotAsync(string owner, string repo, CancellationToken cancellationToken)
    {
        var key = GitHubApi.Key(owner, repo);
        if (_gitHubCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var snapshot = await _gitHub.GetRepositoryAsync(owner, repo, cancellationToken);
        _gitHubCache[key] = snapshot;
        _gitHubCache[GitHubApi.Key(snapshot.Owner, snapshot.Repo)] = snapshot;
        return snapshot;
    }

    private async Task<DateTimeOffset?> LatestGitLabDateAsync(string url, CancellationToken cancellationToken)
    {
        var fetch = await _http.GetAsync(url, cancellationToken);
        if (!fetch.Success)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            return null;
        }

        if (doc.RootElement[0].TryGetProperty("updated_at", out var updated) &&
            DateTimeOffset.TryParse(updated.GetString(), out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private async Task<DateTimeOffset?> LatestBitbucketDateAsync(string url, string field, CancellationToken cancellationToken)
    {
        var fetch = await _http.GetAsync(url, cancellationToken);
        if (!fetch.Success)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (!doc.RootElement.TryGetProperty("values", out var values) ||
            values.ValueKind != JsonValueKind.Array ||
            values.GetArrayLength() == 0)
        {
            return null;
        }

        if (values[0].TryGetProperty(field, out var dateEl) &&
            DateTimeOffset.TryParse(dateEl.GetString(), out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private async Task<string?> SearchNuGetAsync(string projectName, string projectUrl, CancellationToken cancellationToken)
    {
        var query = Uri.EscapeDataString(projectName);
        var fetch = await _http.GetAsync($"https://azuresearch-usnc.nuget.org/query?q={query}&take=5", cancellationToken);
        if (!fetch.Success)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var item in data.EnumerateArray())
        {
            var id = item.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            if (id is null)
            {
                continue;
            }

            if (NameMatcher.MatchesPackage(projectName, id))
            {
                return id;
            }

            var packageProjectUrl = item.TryGetProperty("projectUrl", out var projectEl) ? projectEl.GetString() : null;
            var description = item.TryGetProperty("description", out var descEl) ? descEl.GetString() ?? "" : "";
            var title = item.TryGetProperty("title", out var titleEl) ? titleEl.GetString() ?? "" : "";
            if (UrlNormalizer.HomepageMatches(packageProjectUrl, projectUrl) &&
                (description.Contains(projectName, StringComparison.OrdinalIgnoreCase) ||
                 title.Contains(projectName, StringComparison.OrdinalIgnoreCase)))
            {
                return id;
            }
        }

        return null;
    }

    private async Task<DateTimeOffset?> LatestNuGetPublishAsync(string packageId, CancellationToken cancellationToken)
    {
        var id = packageId.ToLowerInvariant();
        var fetch = await _http.GetAsync($"https://api.nuget.org/v3/registration5-gz-semver2/{Uri.EscapeDataString(id)}/index.json", cancellationToken);
        if (!fetch.Success)
        {
            fetch = await _http.GetAsync($"https://api.nuget.org/v3/registration5-semver1/{Uri.EscapeDataString(id)}/index.json", cancellationToken);
        }

        if (!fetch.Success)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        DateTimeOffset? latest = null;
        if (!doc.RootElement.TryGetProperty("items", out var pages))
        {
            return null;
        }

        foreach (var page in pages.EnumerateArray())
        {
            JsonElement items;
            if (page.TryGetProperty("items", out items) && items.ValueKind == JsonValueKind.Array)
            {
                latest = MaintenanceEvaluator.Max(latest, MaxPublished(items));
                continue;
            }

            if (page.TryGetProperty("@id", out var pageId))
            {
                var pageFetch = await _http.GetAsync(pageId.GetString()!, cancellationToken);
                if (!pageFetch.Success)
                {
                    continue;
                }

                using var pageDoc = JsonDocument.Parse(pageFetch.Body);
                if (pageDoc.RootElement.TryGetProperty("items", out items))
                {
                    latest = MaintenanceEvaluator.Max(latest, MaxPublished(items));
                }
            }
        }

        return latest;
    }

    private static DateTimeOffset? MaxPublished(JsonElement items)
    {
        DateTimeOffset? latest = null;
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("catalogEntry", out var entry))
            {
                continue;
            }

            if (entry.TryGetProperty("published", out var published) &&
                DateTimeOffset.TryParse(published.GetString(), out var parsed) &&
                parsed.Year > 1901)
            {
                latest = MaintenanceEvaluator.Max(latest, parsed);
            }
        }

        return latest;
    }

    private async Task<DateTimeOffset?> FindChangelogDateAsync(string pageUrl, string html, CancellationToken cancellationToken)
    {
        var links = ExtractLinks(html, pageUrl)
            .Where(link => ChangelogHint().IsMatch(link))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        DateTimeOffset? newest = ExtractNewestDate(html, changelogContextOnly: true);
        newest = MaintenanceEvaluator.Max(newest, ExtractReleaseDate(html));
        foreach (var link in links)
        {
            var fetch = await _http.GetAsync(link, cancellationToken);
            if (!fetch.Success)
            {
                continue;
            }

            newest = MaintenanceEvaluator.Max(newest, ExtractNewestDate(fetch.Body, changelogContextOnly: false));
        }

        return newest;
    }

    internal static DateTimeOffset? ExtractReleaseDate(string text)
    {
        var match = ReleaseSentence().Match(text);
        if (!match.Success)
        {
            return null;
        }

        return ExtractNewestDate(match.Value, changelogContextOnly: false);
    }

    private static DateTimeOffset? LatestRssDate(string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            DateTimeOffset? newest = null;
            foreach (var item in doc.Descendants("item"))
            {
                var pub = item.Element("pubDate")?.Value;
                if (TryParseRssDate(pub, out var parsed))
                {
                    newest = MaintenanceEvaluator.Max(newest, parsed);
                }
            }

            return newest;
        }
        catch
        {
            return ExtractNewestDate(xml, changelogContextOnly: false);
        }
    }

    private static DateTimeOffset? LatestSourceForgeActivity(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("timeline", out var timeline) || timeline.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            DateTimeOffset? newest = null;
            foreach (var item in timeline.EnumerateArray())
            {
                if (item.TryGetProperty("published", out var published) && published.TryGetInt64(out var ms))
                {
                    newest = MaintenanceEvaluator.Max(newest, DateTimeOffset.FromUnixTimeMilliseconds(ms));
                }
            }

            return newest;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindMarketplaceSourceRepo(JsonElement extension)
    {
        if (!extension.TryGetProperty("versions", out var versions) || versions.GetArrayLength() == 0)
        {
            return null;
        }

        var version = versions[0];
        if (version.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Array)
        {
            foreach (var prop in props.EnumerateArray())
            {
                var key = prop.TryGetProperty("key", out var keyEl) ? keyEl.GetString() ?? "" : "";
                var value = prop.TryGetProperty("value", out var valueEl) ? valueEl.GetString() ?? "" : "";
                if (key.Contains("github", StringComparison.OrdinalIgnoreCase) ||
                    key.Contains("repo", StringComparison.OrdinalIgnoreCase) ||
                    value.Contains("github.com", StringComparison.OrdinalIgnoreCase))
                {
                    var parsed = UrlNormalizer.TryParseGitHub(value);
                    if (parsed is { IsOrgOnly: false })
                    {
                        return $"{parsed.Owner}/{parsed.Repo}";
                    }
                }
            }
        }

        var blob = extension.ToString();
        foreach (var repo in ExtractGitHubRepos(blob, ""))
        {
            return repo;
        }

        return null;
    }

    internal static List<string> ExtractGitHubRepos(string text, string projectName)
    {
        var matches = GitHubRepoUrl().Matches(text);
        var scored = new List<(string Repo, int Score)>();
        foreach (Match match in matches)
        {
            var owner = match.Groups[1].Value;
            var repo = match.Groups[2].Value;
            if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            {
                repo = repo[..^4];
            }

            if (IsIgnoredGitHubOwner(owner) || IsIgnoredGitHubRepo(repo))
            {
                continue;
            }

            var key = $"{owner}/{repo}";
            var score = 10 + NameMatcher.ScoreRepo(projectName, owner, repo);

            var index = match.Index;
            var windowStart = Math.Max(0, index - 80);
            var window = text.Substring(windowStart, Math.Min(160, text.Length - windowStart));
            if (SourceHint().IsMatch(window))
            {
                score += 20;
            }

            scored.Add((key, score));
        }

        return scored
            .GroupBy(x => x.Repo, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(x => x.Score)
            .Select(x => x.Repo)
            .Take(5)
            .ToList();
    }

    private static string? ExtractNuGetPackage(string html)
    {
        var match = NuGetPackageUrl().Match(html);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static List<string> ExtractLinks(string html, string baseUrl)
    {
        var links = new List<string>();
        foreach (Match match in HrefUrl().Matches(html))
        {
            var href = match.Groups[1].Value;
            if (Uri.TryCreate(href, UriKind.Absolute, out var absolute))
            {
                if (absolute.Scheme is "http" or "https")
                {
                    links.Add(absolute.ToString());
                }
            }
            else if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var bas) &&
                     Uri.TryCreate(bas, href, out var combined) &&
                     combined.Scheme is "http" or "https")
            {
                links.Add(combined.ToString());
            }
        }

        return links;
    }

    internal static DateTimeOffset? ExtractNewestDate(string text, bool changelogContextOnly)
    {
        var sample = text;
        if (changelogContextOnly)
        {
            var idx = IndexOfAny(text, "changelog", "release notes", "release history", "what's new", "whats new");
            if (idx < 0)
            {
                return null;
            }

            sample = text.Substring(Math.Max(0, idx - 200), Math.Min(8000, text.Length - Math.Max(0, idx - 200)));
        }

        sample = HtmlTag().Replace(sample, " ");
        sample = OrdinalSuffix().Replace(sample, "$1");

        DateTimeOffset? newest = null;
        foreach (Match match in IsoDate().Matches(sample))
        {
            if (DateTimeOffset.TryParse(match.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) &&
                parsed.Year is >= 1990 and <= 2100)
            {
                newest = MaintenanceEvaluator.Max(newest, parsed);
            }
        }

        foreach (Match match in LongDate().Matches(sample))
        {
            if (DateTimeOffset.TryParse(match.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) &&
                parsed.Year is >= 1990 and <= 2100)
            {
                newest = MaintenanceEvaluator.Max(newest, parsed);
            }
        }

        foreach (Match match in ShortDate().Matches(sample))
        {
            if (DateTimeOffset.TryParse(match.Value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed) &&
                parsed.Year is >= 1990 and <= 2100)
            {
                newest = MaintenanceEvaluator.Max(newest, parsed);
            }
        }

        return newest;
    }

    private static int IndexOfAny(string text, params string[] needles)
    {
        var best = -1;
        foreach (var needle in needles)
        {
            var idx = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0 && (best < 0 || idx < best))
            {
                best = idx;
            }
        }

        return best;
    }

    private static bool TryParseRssDate(string? value, out DateTimeOffset parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Replace(" UT", " +0000", StringComparison.OrdinalIgnoreCase);
        return DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out parsed);
    }

    private static string? GetQueryValue(string query, string name)
    {
        var trimmed = query.StartsWith('?') ? query[1..] : query;
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2 && pair[0].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pair[1]);
            }
        }

        return null;
    }

    private static bool IsIgnoredGitHubOwner(string owner) =>
        owner.Equals("features", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("topics", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("settings", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("marketplace", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("orgs", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("login", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("about", StringComparison.OrdinalIgnoreCase);

    private static bool IsIgnoredGitHubRepo(string repo) =>
        repo.Equals("sponsors", StringComparison.OrdinalIgnoreCase);

    private static void MarkUnknown(ProjectRecord project, string signal, string notes)
    {
        project.Maintenance = MaintenanceStatus.Unknown;
        project.Health.SignalUsed = signal;
        project.Health.Notes = notes;
    }

    private static ValidationIssue Problem(ProjectRecord project, string message) => new()
    {
        ProjectId = project.Id,
        Name = project.Name,
        Url = project.Url,
        Message = message
    };

    [GeneratedRegex(@"https?://(?:www\.)?github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex GitHubRepoUrl();

    [GeneratedRegex(@"location\.replace\(['""]([^'""]+)['""]\)|http-equiv=[""']refresh[""'][^>]*url=([^'"">\s]+)", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlRedirect();

    [GeneratedRegex(@"https?://(?:www\.)?nuget\.org/packages/([A-Za-z0-9_.-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex NuGetPackageUrl();

    [GeneratedRegex(@"href\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex HrefUrl();

    [GeneratedRegex(@"changelog|release[- ]notes|releases|history|whats-new|what's new|release-history", RegexOptions.IgnoreCase)]
    private static partial Regex ChangelogHint();

    [GeneratedRegex(@"<script[^>]+src=[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptSrc();

    [GeneratedRegex(@"released on\s+[^.<]{0,40}", RegexOptions.IgnoreCase)]
    private static partial Regex ReleaseSentence();

    [GeneratedRegex(@"(\d)\s*(st|nd|rd|th)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OrdinalSuffix();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"github|source|repository|repo", RegexOptions.IgnoreCase)]
    private static partial Regex SourceHint();

    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}(?:[T ][0-9:.+Z-]+)?\b")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"\b(?:January|February|March|April|May|June|July|August|September|October|November|December)\s+\d{1,2}\s*,?\s*\d{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex LongDate();

    [GeneratedRegex(@"\b(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\s+\d{1,2},?\s+\d{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex ShortDate();
}
