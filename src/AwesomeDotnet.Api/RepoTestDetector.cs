using System.Text.RegularExpressions;

namespace AwesomeDotnet.Api;

public sealed class RepoInspection
{
    public bool Attempted { get; init; }
    public bool Succeeded { get; init; }
    public bool TestsFound { get; init; }
    public string? TestEvidence { get; init; }
    public bool CoverageReportingFound { get; init; }
    public string? CoverageReportingEvidence { get; init; }
}

public static class RepoTestDetector
{
    public const int MaxProjectFilesToFetch = 6;

    private static readonly HashSet<string> TestDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "test", "tests", "unittest", "unittests", "unit-test", "unit-tests", "unit_test", "unit_tests",
        "integrationtest", "integrationtests", "integration-test", "integration-tests",
        "integration_test", "integration_tests"
    };

    private static readonly HashSet<string> CoverageConfigNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "codecov.yml", "codecov.yaml", ".codecov.yml", ".codecov.yaml",
        "coverlet.runsettings", "coverage.runsettings", ".coveragerc", "coverlet.json"
    };

    private static readonly Regex TestProjectFileName = new(
        @"(?:^|[.\-_])(?:Unit|Integration)?Tests?(?:\.(?:cs|fs|vb)proj)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex TestSourceFileName = new(
        @"Tests\.(?:cs|fs|vb)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex TestProjectContent = new(
        @"Microsoft\.NET\.Test\.Sdk|\bxunit\b|\bnunit\b|\bmstest\b|\btunit\b|IsTestProject\s*>\s*true|coverlet|fluentassertions|shouldly",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex CoverageReportingReadme = new(
        @"codecov\.io|coveralls\.io|img\.shields\.io/[^\s)]*coverage|codecov\.yml|coverlet",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool ReadmeMentionsTests(string? readme) =>
        !string.IsNullOrWhiteSpace(readme) && StabilityScorer.TestsMentioned(readme);

    public static bool TryFindTestsInPaths(IEnumerable<string> paths, out string? evidence)
    {
        foreach (var path in paths)
        {
            if (LooksLikeTestPath(path))
            {
                evidence = path;
                return true;
            }
        }

        evidence = null;
        return false;
    }

    public static bool LooksLikeTestPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (IsTestName(part))
            {
                return true;
            }
        }

        var fileName = parts.Length == 0 ? path : parts[^1];
        return TestProjectFileName.IsMatch(fileName) || TestSourceFileName.IsMatch(fileName);
    }

    public static bool ProjectFileIndicatesTests(string? content) =>
        !string.IsNullOrWhiteSpace(content) && TestProjectContent.IsMatch(content);

    public static bool TryFindCoverageReporting(IEnumerable<string> paths, string? readme, out string? evidence)
    {
        foreach (var path in paths)
        {
            var fileName = Path.GetFileName(path.Replace('\\', '/'));
            if (CoverageConfigNames.Contains(fileName))
            {
                evidence = path;
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(readme) && CoverageReportingReadme.IsMatch(readme))
        {
            evidence = "README coverage badge or coverage tool mention";
            return true;
        }

        evidence = null;
        return false;
    }

    public static IReadOnlyList<string> SelectProjectFilesToFetch(IEnumerable<string> paths)
    {
        var candidates = paths
            .Where(IsProjectOrBuildFile)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return candidates
            .OrderBy(path => LooksLikeTestPath(path) ? 0 : IsSharedBuildFile(path) ? 1 : 2)
            .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
            .Take(MaxProjectFilesToFetch)
            .ToList();
    }

    public static bool IsProjectOrBuildFile(string path)
    {
        var fileName = Path.GetFileName(path.Replace('\\', '/'));
        return fileName.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
               fileName.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) ||
               fileName.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSharedBuildFile(string path)
    {
        var fileName = Path.GetFileName(path.Replace('\\', '/'));
        return fileName.Equals("Directory.Build.props", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTestName(string name)
    {
        if (TestDirectoryNames.Contains(name))
        {
            return true;
        }

        var stem = StripKnownExtension(name);
        if (TestDirectoryNames.Contains(stem))
        {
            return true;
        }

        return stem.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase) ||
               stem.EndsWith(".Test", StringComparison.OrdinalIgnoreCase) ||
               stem.EndsWith(".UnitTests", StringComparison.OrdinalIgnoreCase) ||
               stem.EndsWith(".UnitTest", StringComparison.OrdinalIgnoreCase) ||
               stem.EndsWith(".IntegrationTests", StringComparison.OrdinalIgnoreCase) ||
               stem.EndsWith(".IntegrationTest", StringComparison.OrdinalIgnoreCase) ||
               (stem.EndsWith("Tests", StringComparison.OrdinalIgnoreCase) && stem.Length > 5) ||
               (stem.EndsWith("UnitTests", StringComparison.OrdinalIgnoreCase) && stem.Length > 9);
    }

    private static string StripKnownExtension(string name)
    {
        foreach (var extension in new[] { ".csproj", ".fsproj", ".vbproj", ".cs", ".fs", ".vb" })
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return name[..^extension.Length];
            }
        }

        return name;
    }
}
