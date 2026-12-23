namespace AwesomeDotnet.Api;

public sealed record GitHubTarget(string Owner, string Repo)
{
    public string NormalizedRepo => $"github:{Owner.ToLowerInvariant()}/{Repo.ToLowerInvariant()}";
}

public static class UrlNormalizer
{
    public static bool TryParseHttpsUrl(string? value, out Uri uri, out string error)
    {
        uri = null!;
        error = "";
        if (string.IsNullOrWhiteSpace(value))
        {
            error = "URL is empty.";
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > FieldLimits.Url)
        {
            error = $"URL must be at most {FieldLimits.Url} characters.";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed) ||
            !parsed.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = "URL must be an absolute https URL.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(parsed.Host) || parsed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            error = "URL host is not allowed.";
            return false;
        }

        uri = parsed;
        return true;
    }

    public static GitHubTarget? TryParseGitHub(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is not ("github.com" or "www.github.com"))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return null;
        }

        var repo = parts[1];
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            repo = repo[..^4];
        }

        if (string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(repo))
        {
            return null;
        }

        return new GitHubTarget(parts[0], repo);
    }

    public static string? NormalizeRepo(string url) => TryParseGitHub(url)?.NormalizedRepo;

    public static string CanonicalUrlKey(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return url.Trim().TrimEnd('/').ToLowerInvariant();
        }

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty,
            Host = uri.Host.ToLowerInvariant()
        };

        if (builder.Host.StartsWith("www.", StringComparison.Ordinal))
        {
            builder.Host = builder.Host[4..];
        }

        if ((builder.Scheme == "https" && builder.Port == 443) ||
            (builder.Scheme == "http" && builder.Port == 80))
        {
            builder.Port = -1;
        }

        var path = builder.Path.TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        builder.Path = string.IsNullOrEmpty(path) ? "/" : path;
        return builder.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/').ToLowerInvariant();
    }

    public static string? TryParseNugetPackageId(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is not ("nuget.org" or "www.nuget.org"))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || !parts[0].Equals("packages", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var id = Uri.UnescapeDataString(parts[1]).Trim();
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }
}
