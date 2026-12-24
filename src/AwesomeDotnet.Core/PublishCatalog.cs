using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.Core;

public static partial class PublishCatalog
{
    public static async Task<int> ApplyAsync(
        IPublisherStore store,
        string catalogPath,
        CancellationToken cancellationToken) =>
        await ApplyAsync(store, editStore: null, catalogPath, cancellationToken);

    public static async Task<int> ApplyAsync(
        IPublisherStore store,
        ICatalogEditStore? editStore,
        string catalogPath,
        CancellationToken cancellationToken)
    {
        var pending = await LoadUnpublishedAsync(store, cancellationToken);
        var pendingEdits = editStore is null
            ? []
            : (await editStore.ListAllAsync(cancellationToken))
                .Where(item => string.Equals(item.Record.Status, CatalogEditStatuses.Pending, StringComparison.OrdinalIgnoreCase))
                .OrderBy(item => item.Record.UpdatedAt)
                .ToList();

        if (pending.Count == 0 && pendingEdits.Count == 0)
        {
            Console.WriteLine("No approved, unpublished submissions or pending catalog edits.");
            return 0;
        }

        var projects = LoadProjects(catalogPath);
        var pendingDeleteIds = pendingEdits
            .Where(item => item.Record.Delete)
            .Select(item => item.Record.ProjectId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var edited = ApplyPendingEdits(projects, pendingEdits.Select(item => item.Record).ToList());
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

        var remainingIds = projects.Select(project => project.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removedIds = pendingDeleteIds.Where(id => !remainingIds.Contains(id)).ToList();
        var pruned = removedIds.Count > 0 && PruneDeletedProjectReferences(catalogPath, removedIds);

        if (added == 0 && edited == 0)
        {
            if (pruned)
            {
                Console.WriteLine("Removed leftover references for catalog entries already deleted.");
            }
            else
            {
                Console.WriteLine("Approved submissions and pending edits are already reflected in data/projects.json.");
            }

            return 0;
        }

        WriteProjects(catalogPath, projects);
        if (edited > 0)
        {
            Console.WriteLine($"Applied {edited} catalog edit{(edited == 1 ? "" : "s")} to {catalogPath}.");
        }

        if (added > 0)
        {
            Console.WriteLine($"Added {added} submitted project{(added == 1 ? "" : "s")} to {catalogPath}.");
        }

        return 0;
    }

    public static int ApplyPendingEdits(List<ProjectRecord> projects, IReadOnlyList<CatalogEditRecord> edits)
    {
        var byId = projects.ToDictionary(project => project.Id, StringComparer.OrdinalIgnoreCase);
        var applied = 0;
        foreach (var edit in edits)
        {
            if (edit.Delete)
            {
                if (!byId.TryGetValue(edit.ProjectId, out var doomed))
                {
                    Console.WriteLine($"Skipping catalog deletion {edit.Id}: project {edit.ProjectId} is not in the catalog.");
                    continue;
                }

                projects.Remove(doomed);
                byId.Remove(edit.ProjectId);
                applied++;
                Console.WriteLine($"Queued catalog deletion for {doomed.Id}.");
                continue;
            }

            if (!byId.TryGetValue(edit.ProjectId, out var project))
            {
                Console.WriteLine($"Skipping catalog edit {edit.Id}: project {edit.ProjectId} is not in the catalog.");
                continue;
            }

            ApplyListingEdit(project, edit);
            applied++;
            Console.WriteLine($"Queued catalog edit for {project.Id}.");
        }

        return applied;
    }

    public static void ApplyListingEdit(ProjectRecord project, CatalogEditRecord edit)
    {
        project.Name = edit.Name.Trim();
        project.Description = edit.Description.Trim();
        project.CategoryIds = [.. edit.CategoryIds];
        if (edit.Tags is not null)
        {
            project.Tags = [.. edit.Tags];
        }

        project.Url = edit.Url.Trim();
        project.Status = edit.ListingStatus.Trim();
        project.NormalizedRepo = UrlNormalizer.NormalizeRepo(project.Url);
    }

    public static async Task<int> MarkPublishedAsync(
        IPublisherStore store,
        string catalogPath,
        CancellationToken cancellationToken) =>
        await MarkPublishedAsync(store, editStore: null, catalogPath, cancellationToken);

    public static async Task<int> MarkPublishedAsync(
        IPublisherStore store,
        ICatalogEditStore? editStore,
        string catalogPath,
        CancellationToken cancellationToken)
    {
        var pending = await LoadUnpublishedAsync(store, cancellationToken);
        if (pending.Count == 0)
        {
            Console.WriteLine("No approved, unpublished submissions to mark published.");
            if (editStore is not null)
            {
                await MarkEditsAppliedAsync(editStore, catalogPath, cancellationToken);
            }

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

        if (editStore is not null)
        {
            await MarkEditsAppliedAsync(editStore, catalogPath, cancellationToken);
        }

        return 0;
    }

    private static async Task MarkEditsAppliedAsync(
        ICatalogEditStore editStore,
        string catalogPath,
        CancellationToken cancellationToken)
    {
        var pending = (await editStore.ListAllAsync(cancellationToken))
            .Where(item => string.Equals(item.Record.Status, CatalogEditStatuses.Pending, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (pending.Count == 0)
        {
            Console.WriteLine("No pending catalog edits to mark applied.");
            return;
        }

        var projects = LoadProjects(catalogPath);
        var byId = projects.ToDictionary(project => project.Id, StringComparer.OrdinalIgnoreCase);
        var marked = 0;
        foreach (var stored in pending)
        {
            var edit = stored.Record;
            if (edit.Delete)
            {
                if (byId.ContainsKey(edit.ProjectId))
                {
                    Console.WriteLine($"Skipping catalog deletion {edit.Id}: catalog record is still present.");
                    continue;
                }
            }
            else if (!byId.TryGetValue(edit.ProjectId, out var project) || !ListingMatches(project, edit))
            {
                Console.WriteLine($"Skipping catalog edit {edit.Id}: catalog record does not yet match the pending edit.");
                continue;
            }

            var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
            edit.Status = CatalogEditStatuses.Applied;
            edit.AppliedAt = now;
            edit.UpdatedAt = now;
            edit.Audit ??= [];
            edit.Audit.Add(new CatalogEditAuditRecord
            {
                Who = "github-actions",
                When = now,
                Reason = edit.Delete
                    ? "Removed from data/projects.json by the batch publish workflow."
                    : "Applied to data/projects.json by the batch publish workflow.",
                Changes = []
            });
            await editStore.SaveAsync(edit, stored.ETag, cancellationToken);
            marked++;
        }

        Console.WriteLine($"Marked {marked} catalog edit{(marked == 1 ? "" : "s")} applied.");
    }

    internal static bool PruneDeletedProjectReferences(string catalogPath, IReadOnlyCollection<string> deletedIds)
    {
        if (deletedIds.Count == 0)
        {
            return false;
        }

        var dataDirectory = Path.GetDirectoryName(Path.GetFullPath(catalogPath));
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            return false;
        }

        var deleted = deletedIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = false;
        changed |= PruneHistory(dataDirectory, deleted);
        changed |= PruneValidationReport(dataDirectory, deleted);
        changed |= PruneSourceOverrides(dataDirectory, deleted);
        return changed;
    }

    private static bool PruneHistory(string dataDirectory, HashSet<string> deleted)
    {
        var path = Path.Combine(dataDirectory, "status-history.json");
        if (!File.Exists(path))
        {
            return false;
        }

        var history = JsonSerializer.Deserialize(File.ReadAllText(path), RecheckJsonContext.Default.ListStatusHistoryRecord) ?? [];
        var kept = history.Where(row => !deleted.Contains(row.ProjectId)).ToList();
        if (kept.Count == history.Count)
        {
            return false;
        }

        WriteJson(path, JsonSerializer.Serialize(kept, RecheckJsonContext.Default.ListStatusHistoryRecord));
        Console.WriteLine($"Removed {history.Count - kept.Count} status-history row{(history.Count - kept.Count == 1 ? "" : "s")} for deleted catalog entries.");
        return true;
    }

    private static bool PruneValidationReport(string dataDirectory, HashSet<string> deleted)
    {
        var path = Path.Combine(dataDirectory, "validation-report.json");
        if (!File.Exists(path))
        {
            return false;
        }

        var report = JsonSerializer.Deserialize(File.ReadAllText(path), RecheckJsonContext.Default.ValidationReport);
        if (report is null)
        {
            return false;
        }

        var problems = report.Problems.Count;
        var nonGitHub = report.NonGitHub.Count;
        report.Problems = report.Problems.Where(item => !deleted.Contains(item.ProjectId)).ToList();
        report.NonGitHub = report.NonGitHub.Where(item => !deleted.Contains(item.ProjectId)).ToList();
        if (report.Problems.Count == problems && report.NonGitHub.Count == nonGitHub)
        {
            return false;
        }

        WriteJson(path, JsonSerializer.Serialize(report, RecheckJsonContext.Default.ValidationReport));
        Console.WriteLine("Removed validation-report rows for deleted catalog entries.");
        return true;
    }

    private static bool PruneSourceOverrides(string dataDirectory, HashSet<string> deleted)
    {
        var path = Path.Combine(dataDirectory, "source-overrides.json");
        if (!File.Exists(path))
        {
            return false;
        }

        var parsed = JsonNode.Parse(File.ReadAllText(path)) as JsonArray;
        if (parsed is null)
        {
            return false;
        }

        var kept = new JsonArray();
        foreach (var item in parsed)
        {
            var projectId = item?["projectId"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(projectId) || !deleted.Contains(projectId))
            {
                kept.Add(item?.DeepClone());
            }
        }

        if (kept.Count == parsed.Count)
        {
            return false;
        }

        WriteJson(path, kept.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("Removed source-overrides rows for deleted catalog entries.");
        return true;
    }

    private static void WriteJson(string path, string json)
    {
        var temp = path + ".tmp";
        File.WriteAllText(temp, json + Environment.NewLine);
        File.Move(temp, path, overwrite: true);
    }

    private static bool ListingMatches(ProjectRecord project, CatalogEditRecord edit) =>
        string.Equals(project.Name, edit.Name.Trim(), StringComparison.Ordinal) &&
        string.Equals(project.Description, edit.Description.Trim(), StringComparison.Ordinal) &&
        string.Equals(project.Url, edit.Url.Trim(), StringComparison.Ordinal) &&
        string.Equals(project.Status, edit.ListingStatus.Trim(), StringComparison.Ordinal) &&
        project.CategoryIds.SequenceEqual(edit.CategoryIds, StringComparer.Ordinal) &&
        (edit.Tags is null || project.Tags.SequenceEqual(edit.Tags, StringComparer.Ordinal));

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
            CategoryIds = submission.ResolvedCategoryIds(),
            Tags = [.. submission.Tags],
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
