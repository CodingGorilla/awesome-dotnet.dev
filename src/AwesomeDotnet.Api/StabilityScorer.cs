using System.Globalization;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.Api;

public static class StabilityScorer
{
    private static readonly Regex CoverageRegex = new(
        @"(?:coverage|covered)\D{0,24}(\d{1,3}(?:\.\d+)?)\s*%|(\d{1,3}(?:\.\d+)?)\s*%\s*(?:coverage|covered)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex TestsRegex = new(
        @"\b(unit tests?|xunit|nunit|mstest|shouldly|fluentassertions|coverlet|dotnet test)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TestsMentioned(string? readme) =>
        !string.IsNullOrWhiteSpace(readme) && TestsRegex.IsMatch(readme);

    public static (int Score, List<string> Notes, bool TestsFound, double? CoveragePercent) Score(
        string? latestVersion,
        int? openIssues,
        string? readme,
        RepoInspection? repo = null)
    {
        var notes = new List<string>();
        var score = 70;
        notes.Add("Started at 70.");

        if (TryParseVersion(latestVersion, out var version))
        {
            if (version.Major == 0)
            {
                score -= 15;
                notes.Add($"Version {latestVersion} is 0.x (−15).");
            }
            else
            {
                score += 10;
                notes.Add($"Version {latestVersion} is 1.0 or higher (+10).");
            }
        }
        else
        {
            notes.Add("Version unknown (0).");
        }

        if (openIssues is int issues)
        {
            if (issues <= 10)
            {
                score += 5;
                notes.Add($"Open issues {issues} (+5).");
            }
            else if (issues <= 30)
            {
                notes.Add($"Open issues {issues} (0).");
            }
            else if (issues <= 100)
            {
                score -= 10;
                notes.Add($"Open issues {issues} (−10).");
            }
            else
            {
                score -= 20;
                notes.Add($"Open issues {issues} (−20).");
            }
        }
        else
        {
            notes.Add("Open issue count unknown (0).");
        }

        var coverage = TryReadCoverage(readme);
        if (coverage is double percent)
        {
            if (percent >= 80)
            {
                score += 15;
                notes.Add($"Coverage {percent.ToString("0.#", CultureInvariant)}% (+15).");
            }
            else if (percent >= 50)
            {
                score += 5;
                notes.Add($"Coverage {percent.ToString("0.#", CultureInvariant)}% (+5).");
            }
            else
            {
                score -= 10;
                notes.Add($"Coverage {percent.ToString("0.#", CultureInvariant)}% (−10).");
            }
        }
        else
        {
            notes.Add("Coverage not found (0).");
        }

        if (repo?.CoverageReportingFound == true && coverage is null)
        {
            notes.Add($"Coverage reporting noted ({repo.CoverageReportingEvidence}); percentage still comes from the README only (0).");
        }

        var readmeTests = TestsMentioned(readme);
        var repoTests = repo?.Succeeded == true && repo.TestsFound;
        var testsFound = readmeTests || repoTests;
        if (testsFound)
        {
            score += 5;
            notes.Add($"{DescribeTestsFound(readmeTests, repoTests, repo)} (+5).");
        }
        else if (repo?.Attempted == true && repo.Succeeded != true)
        {
            notes.Add("Tests not found (0). Repository lookup failed, so the README result was used. Missing tests do not reject.");
        }
        else
        {
            notes.Add("Tests not found (0). Missing tests do not reject.");
        }

        score = Math.Clamp(score, 0, 100);
        notes.Add($"Clamped score {score}.");
        return (score, notes, testsFound, coverage);
    }

    public static string DescribeTestsFound(bool readmeTests, bool repoTests, RepoInspection? repo)
    {
        if (repoTests && readmeTests)
        {
            return string.IsNullOrWhiteSpace(repo?.TestEvidence)
                ? "Tests found in repo files and README"
                : $"Tests found in repo files ({repo.TestEvidence}) and README";
        }

        if (repoTests)
        {
            return string.IsNullOrWhiteSpace(repo?.TestEvidence)
                ? "Tests found in repo files"
                : $"Tests found in repo files ({repo.TestEvidence})";
        }

        return "Tests mentioned in README";
    }

    public static string? DescribeTestsFoundSource(bool readmeTests, bool repoTests)
    {
        if (repoTests && readmeTests)
        {
            return "repo files and README";
        }

        if (repoTests)
        {
            return "repo files";
        }

        return readmeTests ? "README" : null;
    }

    public static double? TryReadCoverage(string? readme)
    {
        if (string.IsNullOrWhiteSpace(readme))
        {
            return null;
        }

        var match = CoverageRegex.Match(readme);
        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
               value is >= 0 and <= 100
            ? value
            : null;
    }

    private static bool TryParseVersion(string? value, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim().TrimStart('v', 'V');
        var core = trimmed.Split('-', '+')[0];
        if (Version.TryParse(core, out version!))
        {
            return true;
        }

        if (int.TryParse(core, out var major) && major >= 0)
        {
            version = new Version(major, 0);
            return true;
        }

        return false;
    }

    private static CultureInfo CultureInvariant => CultureInfo.InvariantCulture;
}
