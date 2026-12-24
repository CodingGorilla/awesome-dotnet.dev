using System.Text;
using System.Text.Json;

namespace AwesomeDotnet.CatalogChecks;

public sealed class GitHubApi
{
    private readonly HttpFetcher _http;
    private readonly string? _token;

    public GitHubApi(HttpFetcher http, string? token)
    {
        _http = http;
        _token = token;
    }

    public bool HasToken => !string.IsNullOrWhiteSpace(_token);

    public async Task<Dictionary<string, GitHubRepoSnapshot>> GetRepositoriesAsync(
        IReadOnlyList<(string Owner, string Repo)> repos,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var distinct = repos
            .Select(r => (Owner: r.Owner, Repo: r.Repo, Key: Key(r.Owner, r.Repo)))
            .DistinctBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var results = new Dictionary<string, GitHubRepoSnapshot>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < distinct.Count; i += batchSize)
        {
            var batch = distinct.Skip(i).Take(batchSize).ToList();
            var batchResults = await QueryBatchAsync(batch, cancellationToken);
            foreach (var pair in batchResults)
            {
                results[pair.Key] = pair.Value;
            }

            Console.WriteLine($"GitHub GraphQL: {Math.Min(i + batch.Count, distinct.Count)}/{distinct.Count} repositories");
        }

        foreach (var repo in distinct)
        {
            if (results.TryGetValue(repo.Key, out var snapshot) && snapshot.Found)
            {
                continue;
            }

            results[repo.Key] = await GetRepositoryRestAsync(repo.Owner, repo.Repo, cancellationToken);
        }

        return results;
    }

    public async Task<GitHubRepoSnapshot> GetRepositoryAsync(string owner, string repo, CancellationToken cancellationToken)
    {
        var map = await GetRepositoriesAsync([(owner, repo)], 1, cancellationToken);
        return map[Key(owner, repo)];
    }

    public async Task<GitHubTarget> ResolveOrgOrUserAsync(string owner, string projectName, CancellationToken cancellationToken)
    {
        var url = $"https://api.github.com/users/{Uri.EscapeDataString(owner)}/repos?per_page=100&sort=pushed";
        var fetch = await GitHubGetAsync(url, cancellationToken);
        if (!fetch.Success)
        {
            return new GitHubTarget(owner, null, "org-list-failed");
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return new GitHubTarget(owner, null, "org-list-invalid");
        }

        var repos = new List<(string Name, bool Fork, DateTimeOffset? Pushed)>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var name = item.GetProperty("name").GetString() ?? "";
            var fork = item.TryGetProperty("fork", out var forkEl) && forkEl.GetBoolean();
            DateTimeOffset? pushed = null;
            if (item.TryGetProperty("pushed_at", out var pushedEl) && pushedEl.ValueKind == JsonValueKind.String &&
                DateTimeOffset.TryParse(pushedEl.GetString(), out var parsed))
            {
                pushed = parsed;
            }

            repos.Add((name, fork, pushed));
        }

        var ranked = repos
            .Where(r => !r.Fork && !r.Name.Equals(".github", StringComparison.OrdinalIgnoreCase))
            .Select(r => (Repo: r, Score: NameMatcher.ScoreRepo(projectName, owner, r.Name)))
            .Where(x => x.Score >= 80)
            .OrderByDescending(x => x.Score)
            .ThenByDescending(x => x.Repo.Pushed)
            .ToList();
        if (ranked.Count > 0)
        {
            return new GitHubTarget(owner, ranked[0].Repo.Name, "resolved-from-org");
        }

        var preferredCore = repos.FirstOrDefault(r =>
            !r.Fork &&
            (r.Name.Equals(projectName.Replace(" ", ""), StringComparison.OrdinalIgnoreCase) ||
             r.Name.Equals(UrlNormalizer.Slugify(projectName) + "-core", StringComparison.OrdinalIgnoreCase) ||
             r.Name.Equals(owner + "-core", StringComparison.OrdinalIgnoreCase)));
        if (!string.IsNullOrEmpty(preferredCore.Name))
        {
            return new GitHubTarget(owner, preferredCore.Name, "resolved-from-org");
        }

        var nonAux = repos.Where(r => !r.Fork && !r.Name.Equals(".github", StringComparison.OrdinalIgnoreCase)).ToList();
        if (nonAux.Count == 1)
        {
            return new GitHubTarget(owner, nonAux[0].Name, "resolved-from-org-only-repo");
        }

        if (NameMatcher.Matches(projectName, owner) || UrlNormalizer.NormalizeName(projectName) == UrlNormalizer.NormalizeName(owner))
        {
            var ownerPrefixed = nonAux
                .Where(r => UrlNormalizer.NormalizeName(owner).StartsWith(UrlNormalizer.NormalizeName(r.Name), StringComparison.Ordinal) &&
                            UrlNormalizer.NormalizeName(r.Name).Length >= 3)
                .OrderByDescending(r => UrlNormalizer.NormalizeName(r.Name).Length)
                .ThenByDescending(r => r.Pushed)
                .FirstOrDefault();
            if (!string.IsNullOrEmpty(ownerPrefixed.Name))
            {
                return new GitHubTarget(owner, ownerPrefixed.Name, "resolved-from-org");
            }
        }

        foreach (var guess in new[] { owner, UrlNormalizer.Slugify(projectName), projectName.Replace(" ", "") })
        {
            var snapshot = await GetRepositoryAsync(owner, guess, cancellationToken);
            if (snapshot.Found)
            {
                return new GitHubTarget(snapshot.Owner, snapshot.Repo, "resolved-from-org-guess");
            }
        }

        return new GitHubTarget(owner, null, "org-unresolved");
    }

    public static string Key(string owner, string repo) =>
        $"{owner.ToLowerInvariant()}/{repo.ToLowerInvariant()}";

    private async Task<Dictionary<string, GitHubRepoSnapshot>> QueryBatchAsync(
        List<(string Owner, string Repo, string Key)> batch,
        CancellationToken cancellationToken)
    {
        var query = new StringBuilder();
        query.AppendLine("query {");
        for (var i = 0; i < batch.Count; i++)
        {
            var owner = EscapeGraphQl(batch[i].Owner);
            var repo = EscapeGraphQl(batch[i].Repo);
            query.AppendLine($$"""
                  r{{i}}: repository(owner: "{{owner}}", name: "{{repo}}") {
                    nameWithOwner
                    isArchived
                    url
                    homepageUrl
                    licenseInfo { spdxId }
                    defaultBranchRef {
                      target {
                        ... on Commit {
                          history(first: 1) { nodes { committedDate } }
                        }
                      }
                    }
                    issues(first: 1, orderBy: { field: UPDATED_AT, direction: DESC }) {
                      nodes { updatedAt }
                    }
                    pullRequests(first: 1, orderBy: { field: UPDATED_AT, direction: DESC }) {
                      nodes { updatedAt }
                    }
                  }
                """);
        }

        query.AppendLine("  rateLimit { remaining resetAt }");
        query.AppendLine("}");

        var payload = JsonSerializer.Serialize(new { query = query.ToString() });
        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        var fetch = await _http.SendAsync(
            HttpMethod.Post,
            "https://api.github.com/graphql",
            content,
            GitHubHeaders(),
            cancellationToken);

        var results = new Dictionary<string, GitHubRepoSnapshot>(StringComparer.OrdinalIgnoreCase);
        if (!fetch.Success)
        {
            foreach (var item in batch)
            {
                results[item.Key] = GitHubRepoSnapshot.Failed(item.Owner, item.Repo, fetch.Error ?? $"GraphQL HTTP {fetch.StatusCode}");
            }

            return results;
        }

        using var doc = JsonDocument.Parse(fetch.Body);
        if (doc.RootElement.TryGetProperty("data", out var data) &&
            data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("rateLimit", out var rate) &&
            rate.ValueKind == JsonValueKind.Object &&
            rate.TryGetProperty("remaining", out var remainingEl) &&
            remainingEl.GetInt32() < 50)
        {
            Console.WriteLine($"GitHub GraphQL rate limit remaining: {remainingEl.GetInt32()}");
        }

        for (var i = 0; i < batch.Count; i++)
        {
            var item = batch[i];
            if (data.ValueKind != JsonValueKind.Object ||
                !data.TryGetProperty($"r{i}", out var repoEl) ||
                repoEl.ValueKind != JsonValueKind.Object)
            {
                results[item.Key] = GitHubRepoSnapshot.Missing(item.Owner, item.Repo);
                continue;
            }

            results[item.Key] = ParseRepo(item.Owner, item.Repo, repoEl);
        }

        return results;
    }

    private async Task<GitHubRepoSnapshot> GetRepositoryRestAsync(string owner, string repo, CancellationToken cancellationToken)
    {
        var meta = await GitHubGetAsync($"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}", cancellationToken);
        if (meta.StatusCode == 404)
        {
            return GitHubRepoSnapshot.Missing(owner, repo);
        }

        if (!meta.Success)
        {
            return GitHubRepoSnapshot.Failed(owner, repo, meta.Error ?? $"REST HTTP {meta.StatusCode}");
        }

        using var doc = JsonDocument.Parse(meta.Body);
        var root = doc.RootElement;
        var fullName = root.TryGetProperty("full_name", out var fullEl) ? fullEl.GetString() : $"{owner}/{repo}";
        var archived = root.TryGetProperty("archived", out var archEl) && archEl.GetBoolean();
        var htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? urlEl.GetString() : null;
        var homepage = root.TryGetProperty("homepage", out var homepageEl) ? homepageEl.GetString() : null;
        string? license = null;
        if (root.TryGetProperty("license", out var licEl) && licEl.ValueKind == JsonValueKind.Object &&
            licEl.TryGetProperty("spdx_id", out var spdx))
        {
            license = spdx.GetString();
        }

        var resolvedOwner = owner;
        var resolvedRepo = repo;
        if (!string.IsNullOrEmpty(fullName) && fullName.Contains('/'))
        {
            var parts = fullName.Split('/');
            resolvedOwner = parts[0];
            resolvedRepo = parts[1];
        }

        DateTimeOffset? lastCommit = null;
        var defaultBranch = root.TryGetProperty("default_branch", out var branchEl) ? branchEl.GetString() : "HEAD";
        var commits = await GitHubGetAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(resolvedOwner)}/{Uri.EscapeDataString(resolvedRepo)}/commits?per_page=1&sha={Uri.EscapeDataString(defaultBranch ?? "HEAD")}",
            cancellationToken);
        if (commits.Success)
        {
            using var commitDoc = JsonDocument.Parse(commits.Body);
            if (commitDoc.RootElement.ValueKind == JsonValueKind.Array && commitDoc.RootElement.GetArrayLength() > 0)
            {
                var commit = commitDoc.RootElement[0];
                if (commit.TryGetProperty("commit", out var commitObj) &&
                    commitObj.TryGetProperty("committer", out var committer) &&
                    committer.TryGetProperty("date", out var dateEl) &&
                    DateTimeOffset.TryParse(dateEl.GetString(), out var parsed))
                {
                    lastCommit = parsed;
                }
            }
        }

        DateTimeOffset? lastIssue = await LatestUpdatedAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(resolvedOwner)}/{Uri.EscapeDataString(resolvedRepo)}/issues?state=all&sort=updated&direction=desc&per_page=1",
            cancellationToken);
        DateTimeOffset? lastPr = await LatestUpdatedAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(resolvedOwner)}/{Uri.EscapeDataString(resolvedRepo)}/pulls?state=all&sort=updated&direction=desc&per_page=1",
            cancellationToken);

        return new GitHubRepoSnapshot
        {
            Owner = resolvedOwner,
            Repo = resolvedRepo,
            Found = true,
            QuerySucceeded = true,
            Archived = archived,
            HtmlUrl = htmlUrl,
            HomepageUrl = homepage,
            License = license,
            LastCommitAt = lastCommit,
            LastIssueOrPrActivityAt = MaintenanceEvaluator.Max(lastIssue, lastPr)
        };
    }

    private async Task<DateTimeOffset?> LatestUpdatedAsync(string url, CancellationToken cancellationToken)
    {
        var fetch = await GitHubGetAsync(url, cancellationToken);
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

    private async Task<FetchResult> GitHubGetAsync(string url, CancellationToken cancellationToken)
    {
        return await _http.SendAsync(HttpMethod.Get, url, null, GitHubHeaders(), cancellationToken);
    }

    private Dictionary<string, string> GitHubHeaders()
    {
        var headers = new Dictionary<string, string>
        {
            ["Accept"] = "application/vnd.github+json",
            ["User-Agent"] = HttpFetcher.UserAgent
        };
        if (!string.IsNullOrWhiteSpace(_token))
        {
            headers["Authorization"] = "Bearer " + _token;
        }

        return headers;
    }

    private static GitHubRepoSnapshot ParseRepo(string owner, string repo, JsonElement repoEl)
    {
        var nameWithOwner = repoEl.TryGetProperty("nameWithOwner", out var nwo) ? nwo.GetString() : $"{owner}/{repo}";
        var resolvedOwner = owner;
        var resolvedRepo = repo;
        if (!string.IsNullOrEmpty(nameWithOwner) && nameWithOwner.Contains('/'))
        {
            var parts = nameWithOwner.Split('/');
            resolvedOwner = parts[0];
            resolvedRepo = parts[1];
        }

        DateTimeOffset? lastCommit = null;
        if (repoEl.TryGetProperty("defaultBranchRef", out var branch) &&
            branch.ValueKind == JsonValueKind.Object &&
            branch.TryGetProperty("target", out var target) &&
            target.ValueKind == JsonValueKind.Object &&
            target.TryGetProperty("history", out var history) &&
            history.TryGetProperty("nodes", out var nodes) &&
            nodes.ValueKind == JsonValueKind.Array &&
            nodes.GetArrayLength() > 0 &&
            nodes[0].TryGetProperty("committedDate", out var committed) &&
            DateTimeOffset.TryParse(committed.GetString(), out var commitDate))
        {
            lastCommit = commitDate;
        }

        var lastIssue = FirstUpdated(repoEl, "issues");
        var lastPr = FirstUpdated(repoEl, "pullRequests");
        string? license = null;
        if (repoEl.TryGetProperty("licenseInfo", out var lic) && lic.ValueKind == JsonValueKind.Object &&
            lic.TryGetProperty("spdxId", out var spdx))
        {
            license = spdx.GetString();
        }

        return new GitHubRepoSnapshot
        {
            Owner = resolvedOwner,
            Repo = resolvedRepo,
            Found = true,
            QuerySucceeded = true,
            Archived = repoEl.TryGetProperty("isArchived", out var arch) && arch.GetBoolean(),
            HtmlUrl = repoEl.TryGetProperty("url", out var urlEl) ? urlEl.GetString() : null,
            HomepageUrl = repoEl.TryGetProperty("homepageUrl", out var homeEl) ? homeEl.GetString() : null,
            License = license,
            LastCommitAt = lastCommit,
            LastIssueOrPrActivityAt = MaintenanceEvaluator.Max(lastIssue, lastPr)
        };
    }

    private static DateTimeOffset? FirstUpdated(JsonElement repoEl, string field)
    {
        if (!repoEl.TryGetProperty(field, out var conn) ||
            conn.ValueKind != JsonValueKind.Object ||
            !conn.TryGetProperty("nodes", out var nodes) ||
            nodes.ValueKind != JsonValueKind.Array ||
            nodes.GetArrayLength() == 0)
        {
            return null;
        }

        if (nodes[0].TryGetProperty("updatedAt", out var updated) &&
            DateTimeOffset.TryParse(updated.GetString(), out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static string EscapeGraphQl(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
}

public sealed class GitHubRepoSnapshot
{
    public required string Owner { get; set; }
    public required string Repo { get; set; }
    public bool Found { get; set; }
    public bool QuerySucceeded { get; set; }
    public bool Archived { get; set; }
    public string? HtmlUrl { get; set; }
    public string? HomepageUrl { get; set; }
    public string? License { get; set; }
    public DateTimeOffset? LastCommitAt { get; set; }
    public DateTimeOffset? LastIssueOrPrActivityAt { get; set; }
    public string? Error { get; set; }

    public string NormalizedRepo => $"github:{Owner.ToLowerInvariant()}/{Repo.ToLowerInvariant()}";

    public static GitHubRepoSnapshot Missing(string owner, string repo) => new()
    {
        Owner = owner,
        Repo = repo,
        Found = false,
        QuerySucceeded = true,
        Error = "Repository not found or not public."
    };

    public static GitHubRepoSnapshot Failed(string owner, string repo, string error) => new()
    {
        Owner = owner,
        Repo = repo,
        Found = false,
        QuerySucceeded = false,
        Error = error
    };
}
