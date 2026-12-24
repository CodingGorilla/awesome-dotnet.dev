namespace AwesomeDotnet.CatalogChecks;

public static class NameMatcher
{
    public static bool Matches(string projectName, string candidate)
    {
        var project = UrlNormalizer.NormalizeName(projectName);
        var other = UrlNormalizer.NormalizeName(candidate);
        if (project.Length == 0 || other.Length == 0)
        {
            return false;
        }

        if (project == other)
        {
            return true;
        }

        if (project.Length >= 5 && other.StartsWith(project, StringComparison.Ordinal) &&
            IsAllowedSuffix(other[project.Length..]))
        {
            return true;
        }

        if (other.Length >= 5 && project.StartsWith(other, StringComparison.Ordinal) &&
            IsAllowedSuffix(project[other.Length..]))
        {
            return true;
        }

        return false;
    }

    public static bool MatchesPackage(string projectName, string packageId)
    {
        if (Matches(projectName, packageId))
        {
            return true;
        }

        var project = UrlNormalizer.NormalizeName(projectName);
        var segments = packageId.Split(['.', '-', '_'], StringSplitOptions.RemoveEmptyEntries)
            .Select(UrlNormalizer.NormalizeName)
            .Where(s => s.Length > 0)
            .ToArray();
        if (project.Length < 4 || segments.Length == 0)
        {
            return false;
        }

        if (segments[0] == project)
        {
            return true;
        }

        if (segments.Length <= 3 && segments.Length >= 2 && segments[1] == project)
        {
            return true;
        }

        var normalizedId = UrlNormalizer.NormalizeName(packageId);
        return normalizedId.StartsWith(project, StringComparison.Ordinal) &&
               IsAllowedSuffix(normalizedId[project.Length..]);
    }

    public static bool LooksLikeAuxiliaryRepo(string repoName, string projectName)
    {
        var repo = repoName.ToLowerInvariant();
        var project = projectName.ToLowerInvariant();
        string[] markers = ["sample", "samples", "example", "examples", "demo", "demos", "docs", "documentation"];
        return markers.Any(marker => repo.Contains(marker, StringComparison.Ordinal) && !project.Contains(marker, StringComparison.Ordinal));
    }

    public static int ScoreRepo(string projectName, string owner, string repo)
    {
        if (repo.Equals(".github", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var score = 0;
        if (Matches(projectName, repo))
        {
            score += 80;
        }
        else
        {
            var projectNorm = UrlNormalizer.NormalizeName(projectName);
            var repoNorm = UrlNormalizer.NormalizeName(repo);
            if (projectNorm.Length >= 4 && repoNorm.Length >= 4 &&
                repoNorm.StartsWith(projectNorm, StringComparison.Ordinal) &&
                IsAllowedSuffix(repoNorm[projectNorm.Length..]))
            {
                score += 40;
            }
            else if (repoNorm.Length >= 5 && projectNorm.StartsWith(repoNorm, StringComparison.Ordinal))
            {
                score += 40;
            }
        }

        if (Matches(projectName, owner))
        {
            score += 25;
        }
        else
        {
            var projectNorm = UrlNormalizer.NormalizeName(projectName);
            var ownerNorm = UrlNormalizer.NormalizeName(owner);
            var repoNorm = UrlNormalizer.NormalizeName(repo);
            if (repoNorm.Length >= 5 && ownerNorm.Contains(repoNorm, StringComparison.Ordinal))
            {
                score += 15;
            }
            else if (projectNorm.Length >= 5 && ownerNorm.Contains(projectNorm, StringComparison.Ordinal))
            {
                score += 15;
            }
        }

        var repoLower = repo.ToLowerInvariant();
        if (repoLower.Contains("csharp", StringComparison.Ordinal) ||
            repoLower.Contains("dotnet", StringComparison.Ordinal) ||
            repoLower.EndsWith(".net", StringComparison.Ordinal) ||
            repoLower.Contains("netcore", StringComparison.Ordinal))
        {
            score += 15;
        }

        if (repoLower.Contains("kotlin", StringComparison.Ordinal) ||
            repoLower.Contains("java", StringComparison.Ordinal) ||
            repoLower.Contains("python", StringComparison.Ordinal) ||
            repoLower.Contains("javascript", StringComparison.Ordinal))
        {
            score -= 20;
        }

        if (LooksLikeAuxiliaryRepo(repo, projectName))
        {
            score -= 30;
        }

        if (repoLower.EndsWith("-core", StringComparison.Ordinal) || repoLower.EndsWith(".core", StringComparison.Ordinal))
        {
            score += 10;
        }

        return score;
    }

    private static bool IsAllowedSuffix(string suffix) =>
        suffix.Length == 0 ||
        suffix is "core" or "net" or "csharp" or "dotnet" or "sharp" or "fx" or "sdk" or "cli" or "api" or "framework";

    private static IEnumerable<string> SplitSegments(string value) =>
        value.Split(['.', '-', '_', '/', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(UrlNormalizer.NormalizeName)
            .Where(s => s.Length > 0);
}
