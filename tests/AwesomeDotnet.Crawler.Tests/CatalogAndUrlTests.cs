using AwesomeDotnet.Crawler;

namespace AwesomeDotnet.Crawler.Tests;

public class CatalogAndUrlTests
{
    [Fact]
    public void Normalizes_github_urls_and_fixes_single_slash()
    {
        Assert.Equal("https://github.com/dotnetcore/FreeSql", UrlNormalizer.FixUrl("https:/github.com/dotnetcore/FreeSql"));
        var target = UrlNormalizer.TryParseGitHub("https://github.com/FoundatioFx/Foundatio#caching");
        Assert.NotNull(target);
        Assert.Equal("github:foundatiofx/foundatio", target!.NormalizedRepo);

        var org = UrlNormalizer.TryParseGitHub("https://github.com/HangfireIO");
        Assert.NotNull(org);
        Assert.True(org!.IsOrgOnly);

        Assert.Equal("fsprojects/FSharp.Data", UrlNormalizer.TryGitHubIoRepo("https://fsprojects.github.io/FSharp.Data/"));
        Assert.Equal("sourceforge:dockpanelsuite", UrlNormalizer.NormalizeRepo("https://sourceforge.net/projects/dockpanelsuite/"));
        Assert.Equal("gitlab:sila2/vendors/sila_tecan", UrlNormalizer.NormalizeRepo("https://gitlab.com/SiLA2/vendors/sila_tecan"));
        Assert.Equal("bitbucket:starnick/assimpnet", UrlNormalizer.NormalizeRepo("https://bitbucket.org/Starnick/assimpnet"));
    }

    [Fact]
    public void Rerun_keeps_existing_ids_and_does_not_duplicate()
    {
        var existing = new List<ProjectRecord>
        {
            new()
            {
                Id = "oneof",
                Name = "OneOf",
                Url = "https://github.com/mcintyre321/OneOf",
                OriginalUrl = "https://github.com/mcintyre321/OneOf",
                Description = "old",
                AddedAt = "2026-01-01T00:00:00Z",
                Maintenance = MaintenanceStatus.Active,
                Status = ListingStatus.Listed
            }
        };

        var imported = new List<ProjectRecord>
        {
            new()
            {
                Id = "oneof",
                Name = "OneOf",
                Url = "https://github.com/mcintyre321/OneOf",
                OriginalUrl = "https://github.com/mcintyre321/OneOf",
                Description = "new",
                AddedAt = "2026-12-23T00:00:00Z",
                Maintenance = MaintenanceStatus.Unknown
            }
        };

        CatalogMerger.ApplyExistingIdentity(imported, existing);
        Assert.Single(imported);
        Assert.Equal("oneof", imported[0].Id);
        Assert.Equal("2026-01-01T00:00:00Z", imported[0].AddedAt);
    }

    [Fact]
    public void Rerun_keeps_submitted_projects_missing_from_upstream()
    {
        var imported = new List<ProjectRecord>
        {
            new()
            {
                Id = "oneof",
                Name = "OneOf",
                Url = "https://github.com/mcintyre321/OneOf",
                OriginalUrl = "https://github.com/mcintyre321/OneOf",
                Description = "upstream",
                Source = "quozd-snapshot"
            }
        };
        var existing = new List<ProjectRecord>
        {
            imported[0],
            new()
            {
                Id = "submitted-lib",
                Name = "Submitted Lib",
                Url = "https://github.com/example/submitted-lib",
                OriginalUrl = "https://github.com/example/submitted-lib",
                NormalizedRepo = "github:example/submitted-lib",
                Description = "from a submission",
                Source = "submitted",
                AddedAt = "2026-12-24T00:00:00Z",
                ListedBy = "submitter"
            }
        };

        CatalogMerger.PreserveSubmittedProjects(imported, existing);
        Assert.Equal(2, imported.Count);
        Assert.Contains(imported, project => project.Id == "submitted-lib" && project.Source == "submitted");
    }

    [Fact]
    public void Status_history_records_changes_between_runs_only()
    {
        var previous = new ProjectRecord
        {
            Id = "oneof",
            Name = "OneOf",
            Url = "https://github.com/mcintyre321/OneOf",
            OriginalUrl = "https://github.com/mcintyre321/OneOf",
            Description = "d",
            Maintenance = MaintenanceStatus.Active,
            Status = ListingStatus.Listed,
            Health = new HealthEvidence { RepoArchived = false }
        };
        var current = new ProjectRecord
        {
            Id = "oneof",
            Name = "OneOf",
            Url = previous.Url,
            OriginalUrl = previous.OriginalUrl,
            Description = "d",
            Maintenance = MaintenanceStatus.NoLongerMaintained,
            Status = ListingStatus.Archived,
            Health = new HealthEvidence { RepoArchived = true }
        };

        var history = new List<StatusHistoryRecord>();
        CrawlerRunner.AppendHistory(
            history,
            new Dictionary<string, ProjectRecord> { ["oneof"] = previous },
            [current],
            "run-2",
            DateTimeOffset.Parse("2026-12-23T00:00:00Z"));

        Assert.Equal(3, history.Count);
        Assert.Contains(history, h => h.Field == "maintenance" && h.From == "active" && h.To == "no-longer-maintained");

        var unchanged = new List<StatusHistoryRecord>();
        CrawlerRunner.AppendHistory(
            unchanged,
            new Dictionary<string, ProjectRecord> { ["oneof"] = current },
            [current],
            "run-3",
            DateTimeOffset.Parse("2026-12-24T00:00:00Z"));
        Assert.Empty(unchanged);
    }

    [Fact]
    public void Different_names_sharing_a_repo_are_not_merged()
    {
        var left = new ParsedEntry
        {
            Name = "ServiceStack",
            Url = "https://github.com/ServiceStack/ServiceStack",
            OriginalUrl = "https://github.com/ServiceStack/ServiceStack",
            Description = "a",
            CategoryId = "api"
        };
        var right = new ParsedEntry
        {
            Name = "ServiceStack Redis",
            Url = "https://github.com/ServiceStack/ServiceStack",
            OriginalUrl = "https://github.com/ServiceStack/ServiceStack",
            Description = "b",
            CategoryId = "database-drivers"
        };

        Assert.False(CatalogMerger.SameProject(left, right));
    }

    [Fact]
    public void Name_matcher_rejects_unrelated_packages_and_repos()
    {
        Assert.True(NameMatcher.MatchesPackage("NCrunch", "NCrunch.Framework"));
        Assert.True(NameMatcher.MatchesPackage("Rider", "JetBrains.Rider.SDK"));
        Assert.True(NameMatcher.Matches("NHibernate", "nhibernate-core"));
        Assert.False(NameMatcher.Matches("dotPeek", "dotPeekser.SC.Solr.ManagedSchema"));
        Assert.False(NameMatcher.MatchesPackage("Fiddler", "OpenQA.Selenium.Chrome.Fiddler"));
        Assert.False(NameMatcher.MatchesPackage("MyGet", "Microsoft.AspNet.WebHooks.Receivers.MyGet"));
        Assert.True(NameMatcher.MatchesPackage("Rider", "JetBrains.Rider.SDK"));
        Assert.False(NameMatcher.MatchesPackage("MaterialDesignInXamlToolkit", "Galosys.Foundation.MaterialDesignInXamlToolkit"));
        Assert.False(NameMatcher.Matches("NHibernate", "NHibernate-Search"));
        Assert.True(NameMatcher.ScoreRepo("BouncyCastle", "bcgit", "bc-csharp") >
                    NameMatcher.ScoreRepo("BouncyCastle", "bcgit", "bc-kotlin"));
        Assert.True(UrlNormalizer.HomepageMatches("https://code.visualstudio.com", "https://code.visualstudio.com/"));
        Assert.False(UrlNormalizer.HomepageMatches("https://example.com", "https://code.visualstudio.com/"));
    }

    [Fact]
    public void Parses_ordinal_and_abbreviated_release_dates()
    {
        var ordinal = EntryValidator.ExtractNewestDate("On October 18th, 2025 the playground was updated.", changelogContextOnly: false);
        Assert.Equal(new DateTimeOffset(2025, 10, 18, 0, 0, 0, TimeSpan.Zero), ordinal);

        var abbreviated = EntryValidator.ExtractNewestDate("Cloudsmith changelog Dec 18 2026", changelogContextOnly: false);
        Assert.Equal(new DateTimeOffset(2026, 12, 18, 0, 0, 0, TimeSpan.Zero), abbreviated);

        var released = EntryValidator.ExtractReleaseDate("The latest Tabs Studio v5.7.2 was released on July 1, 2026.");
        Assert.Equal(new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero), released);

        var htmlDate = EntryValidator.ExtractNewestDate("Released December 14<sup>th</sup>, 2026", changelogContextOnly: false);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero), htmlDate);
    }
}
