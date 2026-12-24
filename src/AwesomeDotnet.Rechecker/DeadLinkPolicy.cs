using AwesomeDotnet.CatalogChecks;

namespace AwesomeDotnet.Rechecker;

public enum LinkCheckOutcome
{
    Success,
    QualifyingFailure,
    Inconclusive
}

public static class DeadLinkPolicy
{
    public const int FailuresBeforeDead = 3;

    public static LinkCheckOutcome Classify(ProjectRecord project)
    {
        if (IsQualifyingFailure(project))
        {
            return LinkCheckOutcome.QualifyingFailure;
        }

        if (IsSuccess(project))
        {
            return LinkCheckOutcome.Success;
        }

        return LinkCheckOutcome.Inconclusive;
    }

    public static void Apply(ProjectRecord project, ProjectSnapshot previous, LinkCheckOutcome outcome)
    {
        switch (outcome)
        {
            case LinkCheckOutcome.QualifyingFailure:
                project.Health.ConsecutiveFailures = previous.ConsecutiveFailures + 1;
                if (project.Health.ConsecutiveFailures >= FailuresBeforeDead)
                {
                    project.Status = ListingStatus.Dead;
                }
                else
                {
                    project.Status = previous.Status == ListingStatus.Dead
                        ? ListingStatus.Dead
                        : StatusFromArchiveFlag(project, previous);
                }

                break;

            case LinkCheckOutcome.Success:
                project.Health.ConsecutiveFailures = 0;
                project.Status = StatusFromArchiveFlag(project, previous);
                break;

            default:
                project.Health.ConsecutiveFailures = previous.ConsecutiveFailures;
                project.Status = previous.Status;
                break;
        }
    }

    internal static bool IsQualifyingFailure(ProjectRecord project)
    {
        if (project.Health.HttpStatus is 404 or 410)
        {
            return true;
        }

        if (IsDnsFailure(project.Health.Notes))
        {
            return true;
        }

        var notes = project.Health.Notes ?? "";
        return notes.Equals("Repository not found or not public.", StringComparison.Ordinal) ||
               notes.Contains("GitHub repository was unavailable", StringComparison.Ordinal);
    }

    internal static bool IsDnsFailure(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return ContainsAny(
            text,
            "no such host is known",
            "name or service not known",
            "nodename nor servname",
            "name does not resolve",
            "could not resolve host",
            "temporary failure in name resolution",
            "nodename nor servname provided, or not known");
    }

    private static bool IsSuccess(ProjectRecord project)
    {
        if (project.Maintenance is MaintenanceStatus.Active or MaintenanceStatus.NoLongerMaintained)
        {
            return true;
        }

        if (project.Health.HttpStatus is >= 200 and < 400)
        {
            return true;
        }

        return project.Health.RepoArchived is not null;
    }

    private static string StatusFromArchiveFlag(ProjectRecord project, ProjectSnapshot previous)
    {
        if (project.Health.RepoArchived == true)
        {
            return ListingStatus.Archived;
        }

        if (project.Health.RepoArchived == false)
        {
            return ListingStatus.Listed;
        }

        if (previous.Status == ListingStatus.Dead)
        {
            return previous.RepoArchived == true ? ListingStatus.Archived : ListingStatus.Listed;
        }

        if (project.Status is ListingStatus.Listed or ListingStatus.Archived)
        {
            return project.Status;
        }

        return previous.Status == ListingStatus.Archived ? ListingStatus.Archived : ListingStatus.Listed;
    }

    private static bool ContainsAny(string text, params string[] needles)
    {
        foreach (var needle in needles)
        {
            if (text.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
