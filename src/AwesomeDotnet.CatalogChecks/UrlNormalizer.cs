using System.Text.RegularExpressions;

namespace AwesomeDotnet.CatalogChecks;

public sealed record GitHubTarget(string Owner, string? Repo, string? PathSuffix)
{
    public bool IsOrgOnly => string.IsNullOrEmpty(Repo);
    public string NormalizedRepo => IsOrgOnly
        ? $"github:{Owner.ToLowerInvariant()}"
        : $"github:{Owner.ToLowerInvariant()}/{Repo!.ToLowerInvariant()}";
}

public static partial class UrlNormalizer
{
    public static string FixUrl(string url)
    {
        var trimmed = url.Trim();
        if (trimmed.StartsWith("https:/", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed["https:/".Length..];
        }
        else if (trimmed.StartsWith("http:/", StringComparison.OrdinalIgnoreCase) &&
                 !trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "http://" + trimmed["http:/".Length..];
        }

        return trimmed;
    }

    public static bool UrlWasFixed(string original, string fixedUrl) =>
        !string.Equals(original.Trim(), fixedUrl, StringComparison.Ordinal);

    public static GitHubTarget? TryParseGitHub(string url)
    {
        if (!Uri.TryCreate(FixUrl(url), UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is not ("github.com" or "www.github.com"))
        {
            return null;
        }

        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return null;
        }

        var owner = parts[0];
        if (parts.Length == 1)
        {
            return new GitHubTarget(owner, null, null);
        }

        var repo = parts[1];
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            repo = repo[..^4];
        }

        string? suffix = parts.Length > 2 ? string.Join('/', parts.Skip(2)) : null;
        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            suffix = string.IsNullOrEmpty(suffix) ? uri.Fragment : suffix + uri.Fragment;
        }

        return new GitHubTarget(owner, repo, suffix);
    }

    public static string? NormalizeRepo(string url)
    {
        var github = TryParseGitHub(url);
        if (github is not null)
        {
            return github.NormalizedRepo;
        }

        if (!Uri.TryCreate(FixUrl(url), UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (host is "gitlab.com" or "www.gitlab.com")
        {
            if (parts.Length >= 2)
            {
                return "gitlab:" + string.Join('/', parts).ToLowerInvariant();
            }
        }

        if (host is "bitbucket.org" or "www.bitbucket.org")
        {
            if (parts.Length >= 2)
            {
                return $"bitbucket:{parts[0].ToLowerInvariant()}/{parts[1].ToLowerInvariant()}";
            }
        }

        if (host.Contains("sourceforge.", StringComparison.Ordinal))
        {
            var project = TrySourceForgeProject(uri);
            if (project is not null)
            {
                return "sourceforge:" + project.ToLowerInvariant();
            }
        }

        return null;
    }

    public static string CanonicalUrlKey(string url)
    {
        var fixedUrl = FixUrl(url);
        if (!Uri.TryCreate(fixedUrl, UriKind.Absolute, out var uri))
        {
            return fixedUrl.Trim().TrimEnd('/').ToLowerInvariant();
        }

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty,
            Host = uri.Host.ToLowerInvariant()
        };

        if ((builder.Scheme == "https" && builder.Port == 443) ||
            (builder.Scheme == "http" && builder.Port == 80))
        {
            builder.Port = -1;
        }

        var path = builder.Path.TrimEnd('/');
        builder.Path = string.IsNullOrEmpty(path) ? "/" : path;
        return builder.Uri.GetLeftPart(UriPartial.Path).TrimEnd('/').ToLowerInvariant()
               + (string.IsNullOrEmpty(uri.Query) ? "" : uri.Query.ToLowerInvariant());
    }

    public static bool HomepageMatches(string? homepage, string projectUrl)
    {
        if (string.IsNullOrWhiteSpace(homepage) ||
            !Uri.TryCreate(FixUrl(homepage), UriKind.Absolute, out var home) ||
            !Uri.TryCreate(FixUrl(projectUrl), UriKind.Absolute, out var project))
        {
            return false;
        }

        static string Host(Uri uri) => uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;

        return string.Equals(Host(home), Host(project), StringComparison.OrdinalIgnoreCase);
    }

    public static string HostKind(string url)
    {
        if (TryParseGitHub(url) is not null)
        {
            return "github";
        }

        if (!Uri.TryCreate(FixUrl(url), UriKind.Absolute, out var uri))
        {
            return "unknown";
        }

        var host = uri.Host.ToLowerInvariant();
        if (host.EndsWith(".github.io", StringComparison.Ordinal) || host == "github.io")
        {
            return "github.io";
        }

        if (host is "gitlab.com" or "www.gitlab.com")
        {
            return "gitlab";
        }

        if (host is "bitbucket.org" or "www.bitbucket.org")
        {
            return "bitbucket";
        }

        if (host.Contains("sourceforge.", StringComparison.Ordinal))
        {
            return "sourceforge";
        }

        if (host is "marketplace.visualstudio.com")
        {
            return "vs-marketplace";
        }

        if (host is "www.nuget.org" or "nuget.org")
        {
            return "nuget";
        }

        return "website";
    }

    public static string? TryGitHubIoRepo(string url)
    {
        if (!Uri.TryCreate(FixUrl(url), UriKind.Absolute, out var uri))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (!host.EndsWith(".github.io", StringComparison.Ordinal))
        {
            return null;
        }

        var owner = host[..^".github.io".Length];
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return $"{owner}/{owner}.github.io";
        }

        return $"{owner}/{parts[0]}";
    }

    public static string? TrySourceForgeProject(Uri uri)
    {
        var host = uri.Host.ToLowerInvariant();
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (host is "sourceforge.net" or "www.sourceforge.net")
        {
            if (parts.Length >= 2 && parts[0] is "projects" or "p")
            {
                return parts[1];
            }
        }

        if (host.EndsWith(".sourceforge.net", StringComparison.Ordinal) &&
            host is not ("www.sourceforge.net" or "sourceforge.net"))
        {
            return host[..^".sourceforge.net".Length];
        }

        return null;
    }

    public static string Slugify(string value)
    {
        var lower = value.Trim().ToLowerInvariant();
        lower = lower.Replace("#", "sharp").Replace("+", "plus");
        var slug = NonSlugChars().Replace(lower, "-");
        slug = MultiDash().Replace(slug, "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "item" : slug;
    }

    public static string NormalizeName(string name)
    {
        var chars = name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant);
        return new string(chars.ToArray());
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugChars();

    [GeneratedRegex(@"-+")]
    private static partial Regex MultiDash();
}
