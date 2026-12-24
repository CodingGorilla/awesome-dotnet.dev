using AwesomeDotnet.CatalogChecks;

namespace AwesomeDotnet.CatalogChecks.Tests;

public class CatalogCheckTests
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
