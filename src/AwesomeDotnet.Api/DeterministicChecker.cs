using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace AwesomeDotnet.Api;

public sealed class CheckRunResult
{
    public bool Completed { get; init; }
    public string? IncompleteReason { get; init; }
    public List<CheckResult> Checks { get; init; } = [];
    public string? NormalizedRepo { get; init; }
    public string? NugetPackageId { get; init; }
}

public sealed class DeterministicChecker
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CatalogLookup _catalog;
    private readonly ISubmissionStore _store;
    private readonly SubmissionSettings _settings;

    public DeterministicChecker(
        IHttpClientFactory httpClientFactory,
        CatalogLookup catalog,
        ISubmissionStore store,
        SubmissionSettings settings)
    {
        _httpClientFactory = httpClientFactory;
        _catalog = catalog;
        _store = store;
        _settings = settings;
    }

    public async Task<CheckRunResult> RunAsync(SubmissionRecord submission, CancellationToken cancellationToken)
    {
        var checks = new List<CheckResult>();
        string? normalizedRepo = submission.NormalizedRepo;
        string? nugetPackageId = submission.NugetPackageId;
        var urlKeys = new List<string>();

        try
        {
            AddDeniedUrlCheck(checks, "project", submission.ProjectUrl);

            if (!string.IsNullOrWhiteSpace(submission.ProjectUrl))
            {
                var projectFetch = await ResolveHttpsAsync(submission.ProjectUrl, cancellationToken);
                if (projectFetch.Transient)
                {
                    return Incomplete(checks, projectFetch.Reason, normalizedRepo, nugetPackageId);
                }

                checks.Add(projectFetch.Check("url-resolves", "project"));
                if (projectFetch.FinalUrl is not null)
                {
                    urlKeys.Add(UrlNormalizer.CanonicalUrlKey(projectFetch.FinalUrl));
                    urlKeys.Add(UrlNormalizer.CanonicalUrlKey(submission.ProjectUrl));
                    normalizedRepo ??= UrlNormalizer.NormalizeRepo(projectFetch.FinalUrl)
                        ?? UrlNormalizer.NormalizeRepo(submission.ProjectUrl);
                    AddDeniedUrlCheck(checks, "project", projectFetch.FinalUrl);
                }

                var github = UrlNormalizer.TryParseGitHub(projectFetch.FinalUrl ?? submission.ProjectUrl)
                    ?? UrlNormalizer.TryParseGitHub(submission.ProjectUrl);
                if (github is not null)
                {
                    normalizedRepo = github.NormalizedRepo;
                    var githubChecks = await CheckGitHubAsync(github, cancellationToken);
                    if (githubChecks.Transient)
                    {
                        return Incomplete(checks, githubChecks.Reason, normalizedRepo, nugetPackageId);
                    }

                    checks.AddRange(githubChecks.Checks);
                }
                else
                {
                    checks.Add(new CheckResult
                    {
                        Id = "github-repo",
                        Target = "project",
                        Outcome = CheckOutcomes.Warn,
                        Reason = "Project URL is not a GitHub repository, so GitHub-only checks were skipped."
                    });
                }
            }

            AddDeniedUrlCheck(checks, "nuget", submission.NugetUrl);

            if (!string.IsNullOrWhiteSpace(submission.NugetUrl))
            {
                var nugetFetch = await ResolveHttpsAsync(submission.NugetUrl, cancellationToken);
                if (nugetFetch.Transient)
                {
                    return Incomplete(checks, nugetFetch.Reason, normalizedRepo, nugetPackageId);
                }

                checks.Add(nugetFetch.Check("url-resolves", "nuget"));
                if (nugetFetch.FinalUrl is not null)
                {
                    urlKeys.Add(UrlNormalizer.CanonicalUrlKey(nugetFetch.FinalUrl));
                    urlKeys.Add(UrlNormalizer.CanonicalUrlKey(submission.NugetUrl));
                    AddDeniedUrlCheck(checks, "nuget", nugetFetch.FinalUrl);
                }

                nugetPackageId = UrlNormalizer.TryParseNugetPackageId(nugetFetch.FinalUrl ?? submission.NugetUrl)
                    ?? UrlNormalizer.TryParseNugetPackageId(submission.NugetUrl);
                if (nugetPackageId is null)
                {
                    checks.Add(Fail("nuget-package", "nuget", "NuGet URL must be an https nuget.org package URL."));
                }
                else
                {
                    var packageCheck = await CheckNugetPackageAsync(nugetPackageId, cancellationToken);
                    if (packageCheck.Transient)
                    {
                        return Incomplete(checks, packageCheck.Reason, normalizedRepo, nugetPackageId);
                    }

                    checks.Add(packageCheck.Check);
                }
            }

            var duplicate = await CheckDuplicateAsync(submission.Id, normalizedRepo, urlKeys, nugetPackageId, cancellationToken);
            checks.Add(duplicate);

            return new CheckRunResult
            {
                Completed = true,
                Checks = checks,
                NormalizedRepo = normalizedRepo,
                NugetPackageId = nugetPackageId
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Incomplete(checks, "Deterministic checks timed out.", normalizedRepo, nugetPackageId);
        }
        catch (OperationCanceledException)
        {
            return Incomplete(checks, "Deterministic checks were cancelled before they finished.", normalizedRepo, nugetPackageId);
        }
        catch (HttpRequestException ex)
        {
            return Incomplete(checks, "An upstream request failed: " + ex.Message, normalizedRepo, nugetPackageId);
        }
        catch (IOException ex)
        {
            return Incomplete(checks, "A network error interrupted the checks: " + ex.Message, normalizedRepo, nugetPackageId);
        }
    }

    private async Task<CheckResult> CheckDuplicateAsync(
        string submissionId,
        string? normalizedRepo,
        IReadOnlyList<string> urlKeys,
        string? nugetPackageId,
        CancellationToken cancellationToken)
    {
        var listed = _catalog.FindDuplicate(normalizedRepo, urlKeys, nugetPackageId);
        if (listed is not null)
        {
            return Fail(
                "duplicate",
                "catalog",
                $"Already listed in the catalog as {listed.Name ?? listed.Id}.");
        }

        var existing = await _store.ListAllAsync(cancellationToken);
        foreach (var other in existing)
        {
            if (other.Id == submissionId ||
                other.State is SubmissionStates.RejectedAuto or SubmissionStates.Rejected)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(normalizedRepo) &&
                string.Equals(other.NormalizedRepo, normalizedRepo, StringComparison.OrdinalIgnoreCase))
            {
                return Fail("duplicate", "pending", "A matching submission is already open or pending.");
            }

            if (!string.IsNullOrWhiteSpace(nugetPackageId) &&
                string.Equals(other.NugetPackageId, nugetPackageId, StringComparison.OrdinalIgnoreCase))
            {
                return Fail("duplicate", "pending", "A matching NuGet submission is already open or pending.");
            }

            foreach (var url in new[] { other.ProjectUrl, other.NugetUrl })
            {
                if (!string.IsNullOrWhiteSpace(url) &&
                    urlKeys.Contains(UrlNormalizer.CanonicalUrlKey(url), StringComparer.OrdinalIgnoreCase))
                {
                    return Fail("duplicate", "pending", "A matching submission is already open or pending.");
                }
            }
        }

        return Pass("duplicate", "catalog", "Not already listed or pending.");
    }

    private async Task<GitHubCheckBatch> CheckGitHubAsync(GitHubTarget github, CancellationToken cancellationToken)
    {
        var repoUrl = $"https://api.github.com/repos/{Uri.EscapeDataString(github.Owner)}/{Uri.EscapeDataString(github.Repo)}";
        var repoResponse = await SendGitHubAsync(repoUrl, cancellationToken);
        if (repoResponse.Transient)
        {
            return GitHubCheckBatch.TransientFail(repoResponse.Reason);
        }

        if (repoResponse.StatusCode == HttpStatusCode.NotFound)
        {
            return GitHubCheckBatch.Done(
            [
                Fail("github-exists", "github", "GitHub repository was not found or is not public.")
            ]);
        }

        if (repoResponse.StatusCode is < HttpStatusCode.OK or >= HttpStatusCode.Ambiguous)
        {
            return GitHubCheckBatch.Done(
            [
                Fail("github-exists", "github", $"GitHub repository lookup returned {(int)repoResponse.StatusCode}.")
            ]);
        }

        using var repoDoc = JsonDocument.Parse(repoResponse.Body);
        var root = repoDoc.RootElement;
        var isPrivate = root.TryGetProperty("private", out var privateEl) && privateEl.GetBoolean();
        var archived = root.TryGetProperty("archived", out var archivedEl) && archivedEl.GetBoolean();
        var checks = new List<CheckResult>
        {
            isPrivate
                ? Fail("github-exists", "github", "GitHub repository is private.")
                : Pass("github-exists", "github", "GitHub repository exists and is public."),
            archived
                ? Fail("github-archived", "github", "GitHub repository is archived.")
                : Pass("github-archived", "github", "GitHub repository is not archived.")
        };

        if (root.TryGetProperty("license", out var licenseEl) && licenseEl.ValueKind == JsonValueKind.Object)
        {
            var spdx = licenseEl.TryGetProperty("spdx_id", out var spdxEl) ? spdxEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(spdx) || spdx.Equals("NOASSERTION", StringComparison.OrdinalIgnoreCase))
            {
                checks.Add(new CheckResult
                {
                    Id = "github-license",
                    Target = "github",
                    Outcome = CheckOutcomes.Warn,
                    Reason = "GitHub detected a license file, but no SPDX identifier was asserted."
                });
            }
            else
            {
                checks.Add(Pass("github-license", "github", $"Detected license {spdx}."));
            }
        }
        else
        {
            checks.Add(Fail("github-license", "github", "GitHub repository has no detected license."));
        }

        var readmeUrl = repoUrl + "/readme";
        var readmeResponse = await SendGitHubAsync(readmeUrl, cancellationToken);
        if (readmeResponse.Transient)
        {
            return GitHubCheckBatch.TransientFail(readmeResponse.Reason);
        }

        checks.Add(readmeResponse.StatusCode == HttpStatusCode.OK
            ? Pass("github-readme", "github", "GitHub repository has a README.")
            : Fail("github-readme", "github", "GitHub repository has no README."));

        return GitHubCheckBatch.Done(checks);
    }

    private async Task<NugetPackageCheck> CheckNugetPackageAsync(string packageId, CancellationToken cancellationToken)
    {
        var url = $"https://api.nuget.org/v3-flatcontainer/{Uri.EscapeDataString(packageId.ToLowerInvariant())}/index.json";
        var response = await SendAsync(url, cancellationToken, github: false);
        if (response.Transient)
        {
            return NugetPackageCheck.TransientFail(response.Reason);
        }

        if (response.StatusCode == HttpStatusCode.OK)
        {
            return NugetPackageCheck.Done(Pass("nuget-package", "nuget", $"NuGet package {packageId} exists."));
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return NugetPackageCheck.Done(Fail("nuget-package", "nuget", $"NuGet package {packageId} was not found."));
        }

        return NugetPackageCheck.Done(
            Fail("nuget-package", "nuget", $"NuGet package lookup returned {(int)response.StatusCode}."));
    }

    private async Task<ResolvedUrl> ResolveHttpsAsync(string url, CancellationToken cancellationToken)
    {
        var current = url;
        for (var hop = 0; hop < 8; hop++)
        {
            if (!UrlNormalizer.TryParseHttpsUrl(current, out var uri, out var error))
            {
                return ResolvedUrl.HardFail(error);
            }

            if (await IsPrivateHostAsync(uri.Host, cancellationToken))
            {
                return ResolvedUrl.HardFail("URL resolves to a private or local address.");
            }

            var response = await SendAsync(uri.ToString(), cancellationToken, github: false);
            if (response.Transient)
            {
                return ResolvedUrl.TransientFail(response.Reason);
            }

            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (string.IsNullOrWhiteSpace(response.Location))
                {
                    return ResolvedUrl.HardFail("URL redirected without a Location header.", uri.ToString(), (int)response.StatusCode);
                }

                current = new Uri(uri, response.Location).ToString();
                continue;
            }

            if ((int)response.StatusCode is >= 200 and < 300)
            {
                return ResolvedUrl.Ok(uri.ToString(), (int)response.StatusCode);
            }

            return ResolvedUrl.HardFail(
                $"URL returned HTTP {(int)response.StatusCode}.",
                uri.ToString(),
                (int)response.StatusCode);
        }

        return ResolvedUrl.HardFail("URL redirected too many times.");
    }

    private async Task<HttpSendResult> SendGitHubAsync(string url, CancellationToken cancellationToken) =>
        await SendAsync(url, cancellationToken, github: true);

    private async Task<HttpSendResult> SendAsync(string url, CancellationToken cancellationToken, bool github)
    {
        var client = _httpClientFactory.CreateClient("outbound");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/json, text/html;q=0.8, */*;q=0.5");
        if (github)
        {
            request.Headers.Accept.Clear();
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrWhiteSpace(_settings.GitHubToken))
            {
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _settings.GitHubToken);
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return HttpSendResult.TransientFail("Request timed out.");
        }
        catch (HttpRequestException ex)
        {
            return HttpSendResult.TransientFail(ex.Message);
        }

        using (response)
        {
            var status = response.StatusCode;
            if (status is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
                (int)status >= 500)
            {
                return HttpSendResult.TransientFail($"Upstream returned HTTP {(int)status}.");
            }

            if (github && status == HttpStatusCode.Forbidden)
            {
                return HttpSendResult.TransientFail("GitHub API returned 403, which is often a rate limit.");
            }

            var location = response.Headers.Location?.ToString();
            var body = "";
            if (github || url.Contains("api.nuget.org", StringComparison.OrdinalIgnoreCase))
            {
                body = await response.Content.ReadAsStringAsync(cancellationToken);
            }

            return new HttpSendResult
            {
                StatusCode = status,
                Location = location,
                Body = body
            };
        }
    }

    public async Task<(bool Ok, DateTimeOffset? CreatedAt, string? TransientReason)> GetGitHubAccountCreatedAtAsync(
        string login,
        CancellationToken cancellationToken)
    {
        var response = await SendGitHubAsync(
            $"https://api.github.com/users/{Uri.EscapeDataString(login)}",
            cancellationToken);
        if (response.Transient)
        {
            return (false, null, response.Reason);
        }

        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (false, null, null);
        }

        using var doc = JsonDocument.Parse(response.Body);
        if (doc.RootElement.TryGetProperty("created_at", out var created) &&
            DateTimeOffset.TryParse(created.GetString(), out var createdAt))
        {
            return (true, createdAt, null);
        }

        return (false, null, null);
    }

    private static async Task<bool> IsPrivateHostAsync(string host, CancellationToken cancellationToken)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return IsPrivateAddress(literal);
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length == 0 || addresses.Any(IsPrivateAddress);
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || bytes[0] == 127
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || bytes[0] == 0;
        }

        return false;
    }

    private static CheckRunResult Incomplete(
        List<CheckResult> checks,
        string reason,
        string? normalizedRepo,
        string? nugetPackageId) =>
        new()
        {
            Completed = false,
            IncompleteReason = reason,
            Checks = checks,
            NormalizedRepo = normalizedRepo,
            NugetPackageId = nugetPackageId
        };

    private void AddDeniedUrlCheck(List<CheckResult> checks, string target, string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !_settings.IsDeniedUrl(url))
        {
            return;
        }

        if (checks.Any(check => check.Id == "denied-url" && check.Target == target))
        {
            return;
        }

        checks.Add(Fail(
            "denied-url",
            target,
            target == "nuget"
                ? "This NuGet URL is not allowed."
                : "This project URL is not allowed."));
    }

    private static CheckResult Pass(string id, string target, string reason) => new()
    {
        Id = id,
        Target = target,
        Outcome = CheckOutcomes.Pass,
        Reason = reason
    };

    private static CheckResult Fail(string id, string target, string reason) => new()
    {
        Id = id,
        Target = target,
        Outcome = CheckOutcomes.Fail,
        Reason = reason
    };

    private sealed class HttpSendResult
    {
        public HttpStatusCode StatusCode { get; init; }
        public string? Location { get; init; }
        public string Body { get; init; } = "";
        public bool Transient { get; init; }
        public string Reason { get; init; } = "";

        public static HttpSendResult TransientFail(string reason) => new() { Transient = true, Reason = reason };
    }

    private sealed class ResolvedUrl
    {
        public bool Transient { get; init; }
        public string Reason { get; init; } = "";
        public string? FinalUrl { get; init; }
        public int? StatusCode { get; init; }
        public bool Failed { get; init; }

        public static ResolvedUrl Ok(string finalUrl, int status) => new()
        {
            FinalUrl = finalUrl,
            StatusCode = status,
            Reason = $"URL resolved and returned HTTP {status}."
        };

        public static ResolvedUrl HardFail(string reason, string? finalUrl = null, int? status = null) => new()
        {
            Failed = true,
            Reason = reason,
            FinalUrl = finalUrl,
            StatusCode = status
        };

        public static ResolvedUrl TransientFail(string reason) => new() { Transient = true, Reason = reason };

        public CheckResult Check(string id, string target) => new()
        {
            Id = id,
            Target = target,
            Outcome = Failed ? CheckOutcomes.Fail : CheckOutcomes.Pass,
            Reason = Reason
        };
    }

    private sealed class GitHubCheckBatch
    {
        public bool Transient { get; init; }
        public string Reason { get; init; } = "";
        public List<CheckResult> Checks { get; init; } = [];

        public static GitHubCheckBatch Done(List<CheckResult> checks) => new() { Checks = checks };
        public static GitHubCheckBatch TransientFail(string reason) => new() { Transient = true, Reason = reason };
    }

    private sealed class NugetPackageCheck
    {
        public bool Transient { get; init; }
        public string Reason { get; init; } = "";
        public CheckResult Check { get; init; } = null!;

        public static NugetPackageCheck Done(CheckResult check) => new() { Check = check };
        public static NugetPackageCheck TransientFail(string reason) => new() { Transient = true, Reason = reason };
    }
}
