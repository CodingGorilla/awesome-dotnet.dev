namespace AwesomeDotnet.SiteBuilder;

public static class RepoOwner
{
    public static string? FromProject(ProjectRecord project)
    {
        var fromRepo = FromNormalizedRepo(project.NormalizedRepo)
            ?? FromNormalizedRepo(project.Health.ResolvedRepo);
        if (!string.IsNullOrWhiteSpace(fromRepo))
        {
            return fromRepo;
        }

        return FromUrl(project.Url) ?? FromUrl(project.OriginalUrl);
    }

    public static string? FromNormalizedRepo(string? normalizedRepo)
    {
        if (string.IsNullOrWhiteSpace(normalizedRepo))
        {
            return null;
        }

        var colon = normalizedRepo.IndexOf(':');
        var path = colon >= 0 ? normalizedRepo[(colon + 1)..] : normalizedRepo;
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var slash = path.IndexOf('/');
        var owner = slash >= 0 ? path[..slash] : path;
        return string.IsNullOrWhiteSpace(owner) ? null : owner;
    }

    public static string? FromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return null;
        }

        var host = uri.Host;
        if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            host = host[4..];
        }

        if (host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("gitlab.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("bitbucket.org", StringComparison.OrdinalIgnoreCase))
        {
            var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments.Length > 0 ? segments[0] : host;
        }

        return host;
    }
}
