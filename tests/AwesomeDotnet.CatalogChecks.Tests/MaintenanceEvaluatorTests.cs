using AwesomeDotnet.CatalogChecks;

namespace AwesomeDotnet.CatalogChecks.Tests;

public class MaintenanceEvaluatorTests
{
    private static readonly DateOnly Cutoff = new(2025, 12, 23);

    [Fact]
    public void Active_when_commit_is_within_window_even_if_issues_are_stale()
    {
        var status = MaintenanceEvaluator.EvaluateGitHub(
            DateTimeOffset.Parse("2026-01-02T00:00:00Z"),
            DateTimeOffset.Parse("2024-01-01T00:00:00Z"),
            Cutoff,
            querySucceeded: true);

        Assert.Equal(MaintenanceStatus.Active, status);
    }

    [Fact]
    public void Active_when_issue_activity_is_within_window_even_if_commits_are_stale()
    {
        var status = MaintenanceEvaluator.EvaluateGitHub(
            DateTimeOffset.Parse("2024-01-01T00:00:00Z"),
            DateTimeOffset.Parse("2025-12-23T00:00:00Z"),
            Cutoff,
            querySucceeded: true);

        Assert.Equal(MaintenanceStatus.Active, status);
    }

    [Fact]
    public void No_longer_maintained_only_when_both_signals_are_older_than_cutoff()
    {
        var status = MaintenanceEvaluator.EvaluateGitHub(
            DateTimeOffset.Parse("2025-12-22T23:59:59Z"),
            DateTimeOffset.Parse("2025-06-01T00:00:00Z"),
            Cutoff,
            querySucceeded: true);

        Assert.Equal(MaintenanceStatus.NoLongerMaintained, status);
    }

    [Fact]
    public void Unknown_when_github_query_fails()
    {
        var status = MaintenanceEvaluator.EvaluateGitHub(null, null, Cutoff, querySucceeded: false);
        Assert.Equal(MaintenanceStatus.Unknown, status);
    }

    [Fact]
    public void Single_signal_unknown_when_no_date()
    {
        Assert.Equal(MaintenanceStatus.Unknown, MaintenanceEvaluator.EvaluateSingleSignal(null, Cutoff, signalFound: false));
        Assert.Equal(MaintenanceStatus.Active, MaintenanceEvaluator.EvaluateSingleSignal(DateTimeOffset.Parse("2026-02-01T00:00:00Z"), Cutoff, true));
        Assert.Equal(MaintenanceStatus.NoLongerMaintained, MaintenanceEvaluator.EvaluateSingleSignal(DateTimeOffset.Parse("2024-02-01T00:00:00Z"), Cutoff, true));
    }
}
