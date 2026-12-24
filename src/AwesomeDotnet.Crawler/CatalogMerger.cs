namespace AwesomeDotnet.Crawler;

public static class CatalogMerger
{
    public static (List<ProjectRecord> Projects, ParseReport Report) BuildCatalog(
        ParsedReadme parsed,
        string upstreamCommit,
        DateTimeOffset now)
    {
        var report = new ParseReport
        {
            UpstreamCommit = upstreamCommit,
            ParsedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            CategoryCount = parsed.Categories.Count(c => c.ParentId is null),
            SubcategoryCount = parsed.Categories.Count(c => c.ParentId is not null),
            RawEntryCount = parsed.Entries.Count,
            Problems = [.. parsed.Problems],
            Recoveries = [.. parsed.Recoveries],
            Notes = [.. parsed.Notes],
            OtherLists = [.. parsed.OtherLists],
            Resources = [.. parsed.Resources]
        };

        var kept = new List<ParsedEntry>();
        foreach (var entry in parsed.Entries)
        {
            if (ReadmeParser.IsExcluded(entry))
            {
                report.Excluded.Add(new ExcludedEntry
                {
                    Name = entry.Name,
                    Url = entry.Url,
                    SourceLine = entry.SourceLine,
                    Reason = "Excluded by owner: style-guide / coding-conventions reference, not a project."
                });
                continue;
            }

            kept.Add(entry);
        }

        var groups = new List<List<ParsedEntry>>();
        foreach (var entry in kept)
        {
            var group = groups.FirstOrDefault(g => SameProject(g[0], entry) || g.Any(existing => SameProject(existing, entry)));
            if (group is null)
            {
                groups.Add([entry]);
            }
            else
            {
                group.Add(entry);
            }
        }

        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var projects = new List<ProjectRecord>();
        var mergedDuplicates = 0;

        foreach (var group in groups)
        {
            var primary = ChoosePrimary(group);
            var id = UniqueProjectId(primary, usedIds);
            var categoryIds = group.Select(e => e.CategoryId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var tags = group.SelectMany(e => e.Tags).Distinct(StringComparer.Ordinal).ToList();
            var sourceLines = group.Select(e => e.SourceLine).Distinct().OrderBy(n => n).ToList();
            var description = group
                .Select(e => e.Description)
                .OrderByDescending(d => d.Length)
                .First();

            var url = primary.Url;
            var github = UrlNormalizer.TryParseGitHub(url);
            var normalized = UrlNormalizer.NormalizeRepo(url);

            projects.Add(new ProjectRecord
            {
                Id = id,
                Name = primary.Name,
                Url = url,
                OriginalUrl = primary.OriginalUrl,
                NormalizedRepo = normalized,
                Description = description,
                CategoryIds = categoryIds,
                Tags = tags,
                Source = "quozd-snapshot",
                SourceLine = primary.SourceLine,
                SourceLines = sourceLines,
                Status = ListingStatus.Listed,
                Maintenance = MaintenanceStatus.Unknown,
                Health = new HealthEvidence(),
                AddedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
                ListedBy = "quozd/awesome-dotnet"
            });

            if (group.Count > 1)
            {
                mergedDuplicates += group.Count - 1;
                report.Merged.Add(new MergedEntry
                {
                    Name = primary.Name,
                    ProjectId = id,
                    SourceLines = sourceLines,
                    CategoryIds = categoryIds
                });
            }

            if (github is { IsOrgOnly: true })
            {
                report.Notes.Add(new ParseIssue
                {
                    Line = primary.SourceLine,
                    Kind = "github-org-url",
                    Message = $"'{primary.Name}' links to a GitHub organization or user page ({url}); the crawler will try to resolve a repository.",
                    Raw = url
                });
            }
        }

        report.ExcludedCount = report.Excluded.Count;
        report.MergedDuplicateCount = mergedDuplicates;
        report.ImportedEntryCount = projects.Count;
        return (projects, report);
    }

    public static bool SameProject(ParsedEntry left, ParsedEntry right)
    {
        if (!string.Equals(UrlNormalizer.NormalizeName(left.Name), UrlNormalizer.NormalizeName(right.Name), StringComparison.Ordinal))
        {
            return false;
        }

        var leftKey = UrlNormalizer.CanonicalUrlKey(left.Url);
        var rightKey = UrlNormalizer.CanonicalUrlKey(right.Url);
        if (leftKey == rightKey)
        {
            return true;
        }

        var leftGh = UrlNormalizer.TryParseGitHub(left.Url);
        var rightGh = UrlNormalizer.TryParseGitHub(right.Url);
        if (leftGh is not null && rightGh is not null)
        {
            if (!leftGh.IsOrgOnly && !rightGh.IsOrgOnly &&
                string.Equals(leftGh.NormalizedRepo, rightGh.NormalizedRepo, StringComparison.Ordinal))
            {
                return true;
            }

            if (leftGh.IsOrgOnly && !rightGh.IsOrgOnly &&
                string.Equals(leftGh.Owner, rightGh.Owner, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (rightGh.IsOrgOnly && !leftGh.IsOrgOnly &&
                string.Equals(rightGh.Owner, leftGh.Owner, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        var leftIo = UrlNormalizer.TryGitHubIoRepo(left.Url);
        var rightIo = UrlNormalizer.TryGitHubIoRepo(right.Url);
        if (leftGh is { IsOrgOnly: false } && rightIo is not null &&
            string.Equals(leftGh.Owner + "/" + leftGh.Repo, rightIo, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (rightGh is { IsOrgOnly: false } && leftIo is not null &&
            string.Equals(rightGh.Owner + "/" + rightGh.Repo, leftIo, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static void ApplyExistingIdentity(List<ProjectRecord> imported, List<ProjectRecord> existing)
    {
        if (existing.Count == 0)
        {
            return;
        }

        var byId = existing.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var bySource = existing
            .GroupBy(SourceKey, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in imported)
        {
            ProjectRecord? match = null;
            if (byId.TryGetValue(project.Id, out var idMatch) && used.Add(idMatch.Id))
            {
                match = idMatch;
            }
            else if (bySource.TryGetValue(SourceKey(project), out var sourceMatch) && used.Add(sourceMatch.Id))
            {
                match = sourceMatch;
            }

            if (match is null)
            {
                used.Add(project.Id);
                continue;
            }

            project.Id = match.Id;
            project.AddedAt = match.AddedAt ?? project.AddedAt;
            project.ListedBy = match.ListedBy ?? project.ListedBy;
            if (match.Health.ConsecutiveFailures > 0)
            {
                project.Health.ConsecutiveFailures = match.Health.ConsecutiveFailures;
            }
        }
    }

    public static void PreserveSubmittedProjects(List<ProjectRecord> imported, List<ProjectRecord> existing)
    {
        if (existing.Count == 0)
        {
            return;
        }

        var ids = imported.Select(project => project.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var repos = imported
            .Select(project => project.NormalizedRepo)
            .Where(repo => !string.IsNullOrWhiteSpace(repo))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var urls = imported
            .Select(project => UrlNormalizer.CanonicalUrlKey(project.Url))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var project in existing)
        {
            if (!string.Equals(project.Source, "submitted", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (ids.Contains(project.Id))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(project.NormalizedRepo) && repos.Contains(project.NormalizedRepo))
            {
                continue;
            }

            if (urls.Contains(UrlNormalizer.CanonicalUrlKey(project.Url)))
            {
                continue;
            }

            imported.Add(project);
            ids.Add(project.Id);
            if (!string.IsNullOrWhiteSpace(project.NormalizedRepo))
            {
                repos.Add(project.NormalizedRepo);
            }

            urls.Add(UrlNormalizer.CanonicalUrlKey(project.Url));
        }
    }

    public static string SourceKey(ProjectRecord project) =>
        $"{UrlNormalizer.NormalizeName(project.Name)}|{UrlNormalizer.CanonicalUrlKey(project.Url)}";

    private static ParsedEntry ChoosePrimary(List<ParsedEntry> group)
    {
        return group
            .OrderBy(e => UrlNormalizer.TryParseGitHub(e.Url) is { IsOrgOnly: true } ? 1 : 0)
            .ThenBy(e => UrlNormalizer.HostKind(e.Url) == "github.io" ? 1 : 0)
            .ThenBy(e => e.SourceLine)
            .First();
    }

    private static string UniqueProjectId(ParsedEntry entry, HashSet<string> used)
    {
        var baseId = UrlNormalizer.Slugify(entry.Name);
        var id = baseId;
        if (used.Add(id))
        {
            return id;
        }

        var github = UrlNormalizer.TryParseGitHub(entry.Url);
        if (github is { IsOrgOnly: false })
        {
            id = $"{baseId}-{UrlNormalizer.Slugify(github.Repo!)}";
            if (used.Add(id))
            {
                return id;
            }
        }

        var n = 2;
        while (!used.Add($"{baseId}-{n}"))
        {
            n++;
        }

        return $"{baseId}-{n}";
    }
}
