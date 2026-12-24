namespace AwesomeDotnet.Api;

public static class SubmissionDenyList
{
    public static bool IsDeniedLogin(string login, IReadOnlyList<string> deniedLogins) =>
        deniedLogins.Any(item => item.Equals(login, StringComparison.OrdinalIgnoreCase));

    public static bool MatchesAny(string? candidate, IReadOnlyList<string> deniedUrls)
    {
        if (string.IsNullOrWhiteSpace(candidate) || deniedUrls.Count == 0)
        {
            return false;
        }

        return deniedUrls.Any(denied => Matches(candidate, denied));
    }

    public static bool Matches(string candidate, string denied)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(denied))
        {
            return false;
        }

        if (string.Equals(
                UrlNormalizer.CanonicalUrlKey(candidate),
                UrlNormalizer.CanonicalUrlKey(denied),
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var candidateRepo = UrlNormalizer.NormalizeRepo(candidate);
        var deniedRepo = UrlNormalizer.NormalizeRepo(denied);
        if (!string.IsNullOrWhiteSpace(candidateRepo) &&
            string.Equals(candidateRepo, deniedRepo, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var candidatePackage = UrlNormalizer.TryParseNugetPackageId(candidate);
        var deniedPackage = UrlNormalizer.TryParseNugetPackageId(denied);
        return !string.IsNullOrWhiteSpace(candidatePackage) &&
               candidatePackage.Equals(deniedPackage, StringComparison.OrdinalIgnoreCase);
    }
}
