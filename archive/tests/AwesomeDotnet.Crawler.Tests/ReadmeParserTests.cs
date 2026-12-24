using AwesomeDotnet.Crawler;

namespace AwesomeDotnet.Crawler.Tests;

public class ReadmeParserTests
{
    private static string FixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "sample-readme.md");

    [Fact]
    public void Parses_categories_quirks_and_keeps_other_lists_out_of_projects()
    {
        var parsed = ReadmeParser.Parse(File.ReadAllText(FixturePath));

        Assert.Contains(parsed.Categories, c => c.Id == "algorithms" && c.ParentId is null);
        Assert.Contains(parsed.Categories, c => c.Id == "gui-framework" && c.ParentId == "gui");
        Assert.DoesNotContain(parsed.Entries, e => e.Name == "Awesome .NET Core");
        Assert.DoesNotContain(parsed.Entries, e => e.Name == "Discover .NET");
        Assert.Single(parsed.OtherLists);
        Assert.Single(parsed.Resources);

        var freeSql = Assert.Single(parsed.Entries, e => e.Name == "FreeSql");
        Assert.Equal("https://github.com/dotnetcore/FreeSql", freeSql.Url);
        Assert.Contains(parsed.Recoveries, r => r.Kind == "malformed-url");

        var serviceStackText = Assert.Single(parsed.Entries, e => e.Name == "ServiceStack.Text");
        Assert.Equal("https://github.com/ServiceStack/ServiceStack/tree/main/ServiceStack.Text", serviceStackText.Url);
        Assert.Contains(parsed.Recoveries, r => r.Kind == "malformed-link");

        var aspnet = Assert.Single(parsed.Entries, e => e.Name == "ASP.NET [Core]");
        Assert.Equal("https://dotnet.microsoft.com/apps/aspnet", aspnet.Url);
        Assert.Contains(parsed.Recoveries, r => r.Kind == "nested-brackets");

        var lunr = Assert.Single(parsed.Entries, e => e.Name == "Lunr-Core");
        Assert.True(lunr.Indented);

        var pyrolite = Assert.Single(parsed.Entries, e => e.Name == "Pyrolite");
        Assert.Contains("Python world", pyrolite.Description);

        var epplus = Assert.Single(parsed.Entries, e => e.Name == "EPPlus");
        Assert.Contains("Source Available", epplus.Tags);
        Assert.Contains("Free Tier", epplus.Tags);

        var avalonia = Assert.Single(parsed.Entries, e => e.Name == "Avalonia");
        Assert.Contains("Free", avalonia.Tags);
        Assert.Contains("Proprietary", avalonia.Tags);

        var syncfusion = Assert.Single(parsed.Entries, e => e.Name.StartsWith("Syncfusion"));
        Assert.Contains("$", syncfusion.Tags);
        Assert.Contains("Free for Individuals and Small Businesses", syncfusion.Tags);

        var nts = Assert.Single(parsed.Entries, e => e.Name == "NetTopologySuite");
        Assert.Contains("GIS library", nts.Description);
    }

    [Fact]
    public void Catalog_excludes_style_guides_and_merges_duplicate_listings()
    {
        var parsed = ReadmeParser.Parse(File.ReadAllText(FixturePath));
        var (projects, report) = CatalogMerger.BuildCatalog(parsed, "dfff3b82", DateTimeOffset.Parse("2026-12-23T00:00:00Z"));

        Assert.Equal(2, report.ExcludedCount);
        Assert.DoesNotContain(projects, p => p.Name == "C# Style Guide");
        Assert.DoesNotContain(projects, p => p.Name == "C# Coding Conventions");
        Assert.Contains(projects, p => p.Name == "C# Async Guidance");

        var orleans = Assert.Single(projects, p => p.Name == "Orleans");
        Assert.Equal(2, orleans.CategoryIds.Count);
        Assert.Contains("application-frameworks", orleans.CategoryIds);
        Assert.Contains("distributed-computing", orleans.CategoryIds);

        var hangfire = Assert.Single(projects, p => p.Name == "Hangfire");
        Assert.Equal("https://github.com/HangfireIO/Hangfire", hangfire.Url);
        Assert.Equal(2, hangfire.CategoryIds.Count);

        Assert.Empty(parsed.Problems);
    }

    [Fact]
    public void Unparsed_lines_are_reported_instead_of_dropped()
    {
        const string markdown = """
            ## Misc

            * [Good](https://github.com/example/good) - Fine.

            this line cannot be parsed
            * not a link
            """;

        var parsed = ReadmeParser.Parse(markdown);
        Assert.Single(parsed.Entries);
        Assert.Contains(parsed.Problems, p => p.Kind == "unparsed-line");
        Assert.Contains(parsed.Problems, p => p.Kind == "unparsed-entry");
    }
}
