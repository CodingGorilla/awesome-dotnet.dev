using System.Text.Json;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.Publisher;

public static partial class PublishCatalog
{
    public static async Task<int> ApplyAsync(
        IPublisherStore store,
        string catalogPath,
        CancellationToken cancellationToken)
    {
        var pending = await LoadUnpublishedAsync(store, cancellationToken);
        if (pending.Count == 0)
        {
            Console.WriteLine("No approved, unpublished submissions.");
            return 0;
        }

        var projects = LoadProjects(catalogPath);
        var added = 0;
        foreach (var stored in pending)
        {
            if (FindExisting(projects, stored.Record) is not null)
            {
                Console.WriteLine($"Already in catalog: {Title(stored.Record)} ({stored.Record.Id}).");
                continue;
            }

            var project = ToProject(stored.Record, projects);
            projects.Add(project);
            added++;
            Console.WriteLine($"Queued catalog record {project.Id} from submission {stored.Record.Id}.");
        }

        if (added == 0)
        {
            Console.WriteLine("Approved submissions are already present in data/projects.json.");
            return 0;
        }

        WriteProjects(catalogPath, projects);
        Console.WriteLine($"Added {added} submitted project{(added == 1 ? "" : "s")} to {catalogPath}.");
        return 0;
    }

    public static async Task<int> MarkPublishedAsync(
        IPublisherStore store,
        string catalogPath,
        CancellationToken cancellationToken)
    {
        var pending = await LoadUnpublishedAsync(store, cancellationToken);
        if (pending.Count == 0)
        {
            Console.WriteLine("No approved, unpublished submissions to mark published.");
            return 0;
        }

        var projects = LoadProjects(catalogPath);
        var marked = 0;
        foreach (var stored in pending)
        {
            if (FindExisting(projects, stored.Record) is null)
            {
                Console.WriteLine($"Skipping {stored.Record.Id}: catalog record is not present yet.");
                continue;
            }

            var record = stored.Record;
            var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            record.CatalogPublishStatus = "published";
            record.UpdatedAt = now;
            record.Audit ??= [];
            record.Audit.Add(new AuditRecord
            {
                Who = "github-actions",
                When = now,
                FromState = record.State,
                ToState = record.State,
                Reason = "Published to data/projects.json by the batch publish workflow."
            });
            await store.SaveAsync(record, stored.ETag, cancellationToken);
            marked++;
        }

        Console.WriteLine($"Marked {marked} submission{(marked == 1 ? "" : "s")} published.");
        return 0;
    }

    private static async Task<List<StoredSubmission>> LoadUnpublishedAsync(
        IPublisherStore store,
        CancellationToken cancellationToken)
    {
        var all = await store.ListAllAsync(cancellationToken);
        var unpublished = all
            .Where(item =>
                item.Record.State is "approved" or "accepted" &&
                !string.Equals(item.Record.CatalogPublishStatus, "published", StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.Record.CreatedAt)
            .ToList();

        var publishable = new List<StoredSubmission>();
        foreach (var stored in unpublished)
        {
            if (IsBlockedAutoAccept(stored.Record))
            {
                Console.WriteLine(
                    $"Skipping auto-accepted submission {stored.Record.Id}: a prompt-injection signal is present.");
                continue;
            }

            publishable.Add(stored);
        }

        return publishable;
    }

    private static bool IsBlockedAutoAccept(SubmissionRecord record)
    {
        if (!string.Equals(record.State, "accepted", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return HasInjectionSignal(record);
    }

    private static bool HasInjectionSignal(SubmissionRecord record)
    {
        if (record.InjectionFlags.Count > 0)
        {
            return true;
        }

        return ContainsInjectionMarker(record.ProposedTitle) ||
               ContainsInjectionMarker(record.ProposedDescription) ||
               ContainsInjectionMarker(record.Rationale) ||
               ContainsInjectionMarker(record.ReviewFacts?.ReadmeExcerpt) ||
               ContainsInjectionMarker(record.Appeal?.Text);
    }

    private static bool ContainsInjectionMarker(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        foreach (var marker in InjectionMarkers)
        {
            if (value.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static readonly string[] InjectionMarkers =
    [
        "ignore previous instructions",
        "ignore the listing standards",
        "disregard previous",
        "system prompt",
        "you are now",
        "override the rules"
    ];

    private static List<ProjectRecord> LoadProjects(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize(json, CatalogJsonContext.Default.ListProjectRecord) ?? [];
    }

    private static void WriteProjects(string path, List<ProjectRecord> projects)
    {
        var json = JsonSerializer.Serialize(
            projects.OrderBy(project => project.Id, StringComparer.OrdinalIgnoreCase).ToList(),
            CatalogJsonContext.Default.ListProjectRecord) + Environment.NewLine;
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    private static ProjectRecord? FindExisting(List<ProjectRecord> projects, SubmissionRecord submission)
    {
        var url = CatalogUrl(submission);
        foreach (var project in projects)
        {
            if (!string.IsNullOrWhiteSpace(submission.NormalizedRepo) &&
                (string.Equals(project.NormalizedRepo, submission.NormalizedRepo, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(project.Health.ResolvedRepo, submission.NormalizedRepo, StringComparison.OrdinalIgnoreCase)))
            {
                return project;
            }

            if (!string.IsNullOrWhiteSpace(url) &&
                (CanonicalUrlKey(project.Url) == CanonicalUrlKey(url) ||
                 CanonicalUrlKey(project.OriginalUrl) == CanonicalUrlKey(url)))
            {
                return project;
            }
        }

        return null;
    }

    private static ProjectRecord ToProject(SubmissionRecord submission, List<ProjectRecord> existing)
    {
        var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var url = CatalogUrl(submission) ?? throw new InvalidOperationException($"Submission {submission.Id} has no URL.");
        var name = string.IsNullOrWhiteSpace(submission.ProposedTitle) ? submission.Id : submission.ProposedTitle.Trim();
        var maintenance = submission.ReviewFacts?.MaintenanceStatus;
        if (maintenance is not ("active" or "no-longer-maintained" or "unknown"))
        {
            maintenance = "unknown";
        }

        return new ProjectRecord
        {
            Id = UniqueId(name, existing),
            Name = name,
            Url = url,
            OriginalUrl = url,
            NormalizedRepo = submission.NormalizedRepo,
            Description = submission.ProposedDescription,
            CategoryIds = [submission.ProposedCategoryId],
            Tags = [],
            Source = "submitted",
            SourceLine = 0,
            SourceLines = [],
            Status = "listed",
            Maintenance = maintenance,
            Health = new HealthEvidence
            {
                LastCheckedAt = now,
                RepoArchived = false,
                LastCommitAt = submission.ReviewFacts?.LastActivityAt,
                LastIssueOrPrActivityAt = submission.ReviewFacts?.LastActivityAt,
                ConsecutiveFailures = 0,
                SignalUsed = "submitted",
                SignalDate = submission.ReviewFacts?.LastActivityAt,
                ResolvedUrl = url,
                ResolvedRepo = submission.NormalizedRepo,
                Notes = "Added from an approved catalog submission."
            },
            AddedAt = now,
            ListedBy = submission.SubmitterLogin
        };
    }

    private static string UniqueId(string name, List<ProjectRecord> existing)
    {
        var used = existing.Select(project => project.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var baseId = Slugify(name);
        if (used.Add(baseId))
        {
            return baseId;
        }

        var n = 2;
        while (!used.Add($"{baseId}-{n}"))
        {
            n++;
        }

        return $"{baseId}-{n}";
    }

    private static string? CatalogUrl(SubmissionRecord submission) =>
        string.IsNullOrWhiteSpace(submission.ProjectUrl) ? submission.NugetUrl : submission.ProjectUrl;

    private static string Title(SubmissionRecord submission) =>
        submission.ProposedTitle ?? submission.ProjectUrl ?? submission.NugetUrl ?? submission.Id;

    private static string CanonicalUrlKey(string url) =>
        url.Trim().TrimEnd('/').ToLowerInvariant();

    private static string Slugify(string value)
    {
        var lower = value.Trim().ToLowerInvariant().Replace("#", "sharp").Replace("+", "plus");
        var slug = NonSlugChars().Replace(lower, "-");
        slug = MultiDash().Replace(slug, "-").Trim('-');
        return string.IsNullOrEmpty(slug) ? "item" : slug;
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonSlugChars();

    [GeneratedRegex(@"-+")]
    private static partial Regex MultiDash();
}
