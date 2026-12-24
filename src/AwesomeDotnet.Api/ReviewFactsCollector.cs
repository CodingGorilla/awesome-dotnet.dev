using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.Api;

public sealed class ReviewFactsCollector
{
    private static readonly HashSet<string> OpenSourceSpdx = new(StringComparer.OrdinalIgnoreCase)
    {
        "MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "GPL-2.0", "GPL-2.0-only", "GPL-2.0-or-later",
        "GPL-3.0", "GPL-3.0-only", "GPL-3.0-or-later", "LGPL-2.1", "LGPL-2.1-only", "LGPL-2.1-or-later",
        "LGPL-3.0", "LGPL-3.0-only", "LGPL-3.0-or-later", "MPL-2.0", "ISC", "Unlicense", "CC0-1.0",
        "MS-PL", "MS-RL", "EPL-2.0", "Artistic-2.0", "0BSD", "Zlib", "BSL-1.0"
    };

    private static readonly Regex CommercialMarker = new(
        @"\[\$\]|\[Proprietary\]|\[Free for OSS\]|\bproprietary\b|\bcommercial license\b|\bpaid license\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SubmissionSettings _settings;

    public ReviewFactsCollector(IHttpClientFactory httpClientFactory, SubmissionSettings settings)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings;
    }

    public async Task<ReviewFacts> CollectAsync(SubmissionRecord submission, CancellationToken cancellationToken)
    {
        var github = UrlNormalizer.TryParseGitHub(submission.ProjectUrl ?? "")
            ?? (submission.NormalizedRepo is not null && submission.NormalizedRepo.StartsWith("github:", StringComparison.OrdinalIgnoreCase)
                ? ParseNormalized(submission.NormalizedRepo)
                : null);

        var facts = new ReviewFacts
        {
            IsGitHub = github is not null
        };

        string? readme = null;
        string? licenseSpdx = null;
        string? defaultBranch = null;
        RepoInspection? repoInspection = null;
        if (github is not null)
        {
            var repo = await GetGitHubJsonAsync(
                $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}",
                cancellationToken);
            if (repo is not null)
            {
                facts.OpenIssues = repo.RootElement.TryGetProperty("open_issues_count", out var issues)
                    ? issues.GetInt32()
                    : null;
                if (repo.RootElement.TryGetProperty("license", out var license) &&
                    license.ValueKind == JsonValueKind.Object &&
                    license.TryGetProperty("spdx_id", out var spdx))
                {
                    licenseSpdx = spdx.GetString();
                }

                if (repo.RootElement.TryGetProperty("default_branch", out var branch) &&
                    branch.ValueKind == JsonValueKind.String)
                {
                    defaultBranch = branch.GetString();
                }

                var pushed = ReadDate(repo.RootElement, "pushed_at");
                facts.LastActivityAt = Format(pushed);
                facts.MaintenanceStatus = IsRecent(pushed) ? "active" : "no-longer-maintained";
            }

            var readmeDoc = await GetGitHubJsonAsync(
                $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/readme",
                cancellationToken);
            readme = DecodeReadme(readmeDoc);

            var release = await GetGitHubJsonAsync(
                $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/releases/latest",
                cancellationToken);
            if (release is not null && release.RootElement.TryGetProperty("tag_name", out var tag))
            {
                facts.LatestVersion = tag.GetString();
            }

            var commitDate = await ReadLatestCommitDateAsync(github, cancellationToken);
            var discussionDate = await ReadLatestIssueDateAsync(github, cancellationToken);
            var latest = Max(commitDate, discussionDate, Parse(facts.LastActivityAt));
            facts.LastActivityAt = Format(latest) ?? facts.LastActivityAt;
            facts.MaintenanceStatus = latest is null
                ? "unknown"
                : IsRecent(latest) ? "active" : "no-longer-maintained";

            repoInspection = await InspectRepositoryTestsAsync(github, defaultBranch, readme, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(facts.LatestVersion) && !string.IsNullOrWhiteSpace(submission.NugetPackageId))
        {
            facts.LatestVersion = await ReadNugetVersionAsync(submission.NugetPackageId, cancellationToken);
        }

        var combinedText = string.Join('\n', new[]
        {
            submission.ProposedTitle,
            submission.ProposedDescription,
            submission.Rationale,
            readme
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

        if (!facts.IsGitHub)
        {
            facts.CommercialOrProprietary = CommercialMarker.IsMatch(combinedText);
            facts.CommercialReason = facts.CommercialOrProprietary
                ? "Submitter text or project page looks commercial or proprietary."
                : null;
        }
        else if (!string.IsNullOrWhiteSpace(licenseSpdx) &&
                 !licenseSpdx.Equals("NOASSERTION", StringComparison.OrdinalIgnoreCase) &&
                 !OpenSourceSpdx.Contains(licenseSpdx))
        {
            facts.CommercialOrProprietary = true;
            facts.CommercialReason = $"Detected license {licenseSpdx} is outside the open-source allowlist.";
        }
        else if (CommercialMarker.IsMatch(combinedText))
        {
            facts.CommercialOrProprietary = true;
            facts.CommercialReason = "README or submitter text includes a commercial or proprietary marker.";
        }

        if (!facts.CommercialOrProprietary && CommercialTags.IndicatesCommercial(submission.Tags))
        {
            facts.CommercialOrProprietary = true;
            facts.CommercialReason = "The submission includes a commercial or proprietary tag.";
        }

        var scored = StabilityScorer.Score(facts.LatestVersion, facts.OpenIssues, readme, repoInspection);
        facts.StabilityScore = scored.Score;
        facts.StabilityNotes = scored.Notes;
        facts.TestsFound = scored.TestsFound;
        facts.TestsFoundSource = StabilityScorer.DescribeTestsFoundSource(
            StabilityScorer.TestsMentioned(readme),
            repoInspection?.Succeeded == true && repoInspection.TestsFound);
        facts.CoveragePercent = scored.CoveragePercent;
        facts.CoverageReportingNote = repoInspection?.CoverageReportingFound == true
            ? $"Coverage reporting found ({repoInspection.CoverageReportingEvidence}). Percentage is read from the README only."
            : RepoTestDetector.TryFindCoverageReporting([], readme, out var readmeCoverage)
                ? $"Coverage reporting found ({readmeCoverage}). Percentage is read from the README only."
                : null;
        facts.ReadmeExcerpt = Truncate(readme, _settings.AiReadmeMaxChars);
        return facts;
    }

    private async Task<RepoInspection> InspectRepositoryTestsAsync(
        GitHubTarget github,
        string? defaultBranch,
        string? readme,
        CancellationToken cancellationToken)
    {
        var treeRef = string.IsNullOrWhiteSpace(defaultBranch) ? "HEAD" : defaultBranch;
        var tree = await GetGitHubJsonAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/git/trees/{Uri.EscapeDataString(treeRef)}?recursive=1",
            cancellationToken);
        if (tree is null)
        {
            return new RepoInspection { Attempted = true, Succeeded = false };
        }

        var paths = ReadTreePaths(tree);
        var testsFound = RepoTestDetector.TryFindTestsInPaths(paths, out var testEvidence);
        if (!testsFound)
        {
            foreach (var projectPath in RepoTestDetector.SelectProjectFilesToFetch(paths))
            {
                var content = await GetGitHubFileContentAsync(github, projectPath, cancellationToken);
                if (RepoTestDetector.ProjectFileIndicatesTests(content))
                {
                    testsFound = true;
                    testEvidence = projectPath;
                    break;
                }
            }
        }

        RepoTestDetector.TryFindCoverageReporting(paths, readme, out var coverageEvidence);
        return new RepoInspection
        {
            Attempted = true,
            Succeeded = true,
            TestsFound = testsFound,
            TestEvidence = testEvidence,
            CoverageReportingFound = coverageEvidence is not null,
            CoverageReportingEvidence = coverageEvidence
        };
    }

    private async Task<string?> GetGitHubFileContentAsync(
        GitHubTarget github,
        string path,
        CancellationToken cancellationToken)
    {
        var encodedPath = string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.EscapeDataString));
        var doc = await GetGitHubJsonAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/contents/{encodedPath}",
            cancellationToken);
        return DecodeReadme(doc);
    }

    private static List<string> ReadTreePaths(JsonDocument doc)
    {
        var paths = new List<string>();
        if (!doc.RootElement.TryGetProperty("tree", out var tree) || tree.ValueKind != JsonValueKind.Array)
        {
            return paths;
        }

        foreach (var item in tree.EnumerateArray())
        {
            if (item.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String)
            {
                var value = path.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    paths.Add(value);
                }
            }
        }

        return paths;
    }

    private async Task<DateTimeOffset?> ReadLatestCommitDateAsync(GitHubTarget github, CancellationToken cancellationToken)
    {
        var doc = await GetGitHubJsonAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/commits?per_page=1",
            cancellationToken);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            return null;
        }

        var commit = doc.RootElement[0];
        if (commit.TryGetProperty("commit", out var inner) &&
            inner.TryGetProperty("committer", out var committer))
        {
            return ReadDate(committer, "date");
        }

        return null;
    }

    private async Task<DateTimeOffset?> ReadLatestIssueDateAsync(GitHubTarget github, CancellationToken cancellationToken)
    {
        var doc = await GetGitHubJsonAsync(
            $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}/issues?state=all&sort=updated&per_page=1",
            cancellationToken);
        if (doc is null || doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            return null;
        }

        return ReadDate(doc.RootElement[0], "updated_at");
    }

    private async Task<string?> ReadNugetVersionAsync(string packageId, CancellationToken cancellationToken)
    {
        var url = $"https://api.nuget.org/v3-flatcontainer/{Uri.EscapeDataString(packageId.ToLowerInvariant())}/index.json";
        var doc = await GetJsonAsync(url, github: false, cancellationToken);
        if (doc is null ||
            !doc.RootElement.TryGetProperty("versions", out var versions) ||
            versions.ValueKind != JsonValueKind.Array ||
            versions.GetArrayLength() == 0)
        {
            return null;
        }

        return versions[versions.GetArrayLength() - 1].GetString();
    }

    private async Task<JsonDocument?> GetGitHubJsonAsync(string url, CancellationToken cancellationToken) =>
        await GetJsonAsync(url, github: true, cancellationToken);

    private async Task<JsonDocument?> GetJsonAsync(string url, bool github, CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("outbound");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd(github ? "application/vnd.github+json" : "application/json");
        if (github)
        {
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrWhiteSpace(_settings.GitHubToken))
            {
                request.Headers.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _settings.GitHubToken);
            }
        }

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return null;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            return JsonDocument.Parse(body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static string? DecodeReadme(JsonDocument? doc)
    {
        if (doc is null ||
            !doc.RootElement.TryGetProperty("content", out var content) ||
            content.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            var raw = content.GetString() ?? "";
            var bytes = Convert.FromBase64String(raw.Replace("\n", "", StringComparison.Ordinal));
            return Encoding.UTF8.GetString(bytes);
        }
        catch (FormatException)
        {
            return content.GetString();
        }
    }

    private static GitHubTarget? ParseNormalized(string normalizedRepo)
    {
        var value = normalizedRepo["github:".Length..];
        var parts = value.Split('/', 2);
        return parts.Length == 2 ? new GitHubTarget(parts[0], parts[1]) : null;
    }

    private static DateTimeOffset? ReadDate(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && DateTimeOffset.TryParse(value.GetString(), out var parsed)
            ? parsed
            : null;

    private static DateTimeOffset? Parse(string? value) =>
        DateTimeOffset.TryParse(value, out var parsed) ? parsed : null;

    private static DateTimeOffset? Max(params DateTimeOffset?[] values) =>
        values.Where(value => value is not null).DefaultIfEmpty().Max();

    private static bool IsRecent(DateTimeOffset? value) =>
        value is not null && value.Value >= DateTimeOffset.UtcNow.AddDays(-365);

    private static string? Format(DateTimeOffset? value) =>
        value?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");

    private static string? Truncate(string? value, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxChars ? trimmed : trimmed[..maxChars] + "\n[truncated]";
    }
}
