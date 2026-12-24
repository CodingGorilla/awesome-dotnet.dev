using AwesomeDotnet.Api;

namespace AwesomeDotnet.Api.Tests;

public class StabilityScorerTests
{
    [Fact]
    public void Repo_tests_earn_the_existing_plus_five_and_record_the_source()
    {
        var repo = new RepoInspection
        {
            Attempted = true,
            Succeeded = true,
            TestsFound = true,
            TestEvidence = "test/Skanr.UnitTests"
        };

        var scored = StabilityScorer.Score("1.2.0", 4, "A small helper library.", repo);

        Assert.True(scored.TestsFound);
        Assert.Contains(scored.Notes, note => note.Contains("repo files", StringComparison.Ordinal) && note.Contains("(+5)", StringComparison.Ordinal));
        Assert.Equal(90, scored.Score);
        Assert.Equal("repo files", StabilityScorer.DescribeTestsFoundSource(false, true));
    }

    [Fact]
    public void Readme_still_counts_when_the_repository_lookup_fails()
    {
        var repo = new RepoInspection { Attempted = true, Succeeded = false };
        var scored = StabilityScorer.Score("1.0.0", 2, "Run the unit tests with dotnet test.", repo);

        Assert.True(scored.TestsFound);
        Assert.Contains(scored.Notes, note => note.Contains("README", StringComparison.Ordinal));
        Assert.DoesNotContain(scored.Notes, note => note.Contains("Repository lookup failed", StringComparison.Ordinal));
    }

    [Fact]
    public void Failed_lookup_falls_back_to_readme_and_missing_tests_do_not_reject()
    {
        var repo = new RepoInspection { Attempted = true, Succeeded = false };
        var scored = StabilityScorer.Score("1.0.0", 2, "A small helper library.", repo);

        Assert.False(scored.TestsFound);
        Assert.Contains(scored.Notes, note => note.Contains("Repository lookup failed", StringComparison.Ordinal));
        Assert.Contains(scored.Notes, note => note.Contains("Missing tests do not reject", StringComparison.Ordinal));
        Assert.Equal(85, scored.Score);
    }

    [Fact]
    public void Coverage_reporting_note_does_not_change_the_coverage_weight()
    {
        var repo = new RepoInspection
        {
            Attempted = true,
            Succeeded = true,
            CoverageReportingFound = true,
            CoverageReportingEvidence = "codecov.yml"
        };

        var scored = StabilityScorer.Score("1.0.0", 2, "A small helper library.", repo);

        Assert.Null(scored.CoveragePercent);
        Assert.Contains(scored.Notes, note => note.Contains("codecov.yml", StringComparison.Ordinal));
        Assert.Contains(scored.Notes, note => note.Contains("Coverage not found (0).", StringComparison.Ordinal));
        Assert.Equal(85, scored.Score);
    }
}
