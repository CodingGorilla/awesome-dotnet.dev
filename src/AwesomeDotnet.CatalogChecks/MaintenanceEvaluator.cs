namespace AwesomeDotnet.CatalogChecks;

public static class MaintenanceEvaluator
{
    public static string EvaluateGitHub(
        DateTimeOffset? lastCommitAt,
        DateTimeOffset? lastIssueOrPrActivityAt,
        DateOnly cutoff,
        bool querySucceeded)
    {
        if (!querySucceeded)
        {
            return MaintenanceStatus.Unknown;
        }

        var commitRecent = IsOnOrAfter(lastCommitAt, cutoff);
        var discussionRecent = IsOnOrAfter(lastIssueOrPrActivityAt, cutoff);
        return commitRecent || discussionRecent
            ? MaintenanceStatus.Active
            : MaintenanceStatus.NoLongerMaintained;
    }

    public static string EvaluateSingleSignal(DateTimeOffset? signalDate, DateOnly cutoff, bool signalFound)
    {
        if (!signalFound || signalDate is null)
        {
            return MaintenanceStatus.Unknown;
        }

        return IsOnOrAfter(signalDate, cutoff)
            ? MaintenanceStatus.Active
            : MaintenanceStatus.NoLongerMaintained;
    }

    public static bool IsOnOrAfter(DateTimeOffset? value, DateOnly cutoff)
    {
        if (value is null)
        {
            return false;
        }

        var date = DateOnly.FromDateTime(value.Value.UtcDateTime);
        return date >= cutoff;
    }

    public static DateTimeOffset? Max(params DateTimeOffset?[] values)
    {
        DateTimeOffset? max = null;
        foreach (var value in values)
        {
            if (value is null)
            {
                continue;
            }

            if (max is null || value > max)
            {
                max = value;
            }
        }

        return max;
    }

    public static string? Format(DateTimeOffset? value) =>
        value?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
}
