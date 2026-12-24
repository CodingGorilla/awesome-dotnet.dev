using System.Text.Json;
using AwesomeDotnet.SiteBuilder;

namespace AwesomeDotnet.SiteBuilder.Tests;

public class SiteBuilderTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    [Fact]
    public void Search_index_includes_name_description_categories_tags_and_owner()
    {
        var projects = LoadFixture<List<ProjectRecord>>("projects.json");
        var categories = LoadFixture<List<CategoryRecord>>("categories.json");

        var index = SearchIndexBuilder.Build(projects, categories);
        var avalonia = Assert.Single(index.Documents, d => d.Id == "avalonia");

        Assert.Equal(SearchIndexBuilder.IndexedFields, index.Fields);
        Assert.Equal("Avalonia", avalonia.Name);
        Assert.Contains("Cross-platform UI", avalonia.Description);
        Assert.DoesNotContain("**[Free][Proprietary]**", avalonia.Description);
        Assert.Contains("See [docs](https://docs.avaloniaui.net/).", avalonia.Description);
        Assert.Contains("GUI - Framework", avalonia.Categories);
        Assert.Contains("Free", avalonia.Tags);
        Assert.Equal("avaloniaui", avalonia.Owner);
        Assert.False(avalonia.Archived);

        var gtk = Assert.Single(index.Documents, d => d.Id == "gtksharp");
        Assert.True(gtk.Archived);
        Assert.Equal("mono", gtk.Owner);

        var alglib = Assert.Single(index.Documents, d => d.Id == "alglib");
        Assert.Equal("alglib.net", alglib.Owner);
        Assert.Equal("dead", alglib.Status);
    }

    [Fact]
    public void Generated_readme_keeps_original_wording_and_gui_subcategories()
    {
        var projects = LoadFixture<List<ProjectRecord>>("projects.json");
        var categories = LoadFixture<List<CategoryRecord>>("categories.json");
        var parseReport = LoadFixture<ParseReport>("parse-report.json");

        var readme = ReadmeGenerator.Generate(projects, categories, parseReport);

        Assert.Contains("# Awesome .NET!", readme);
        Assert.Contains("## GUI", readme);
        Assert.Contains("### GUI - Framework", readme);
        Assert.Contains("* [Avalonia](https://github.com/AvaloniaUI/Avalonia) - Cross-platform UI. **[Free][Proprietary]** See [docs](https://docs.avaloniaui.net/).", readme);
        Assert.Contains("* [Gtk#](https://github.com/mono/gtk-sharp) - Gtk+ bindings. <script>alert(1)</script>", readme);
        Assert.Contains("# Other Lists", readme);
        Assert.Contains("* [Awesome .NET Core](https://github.com/thangchung/awesome-dotnet-core) - Another list.", readme);
        Assert.Contains("# Resources", readme);
        Assert.Contains("dfff3b82", readme);
        Assert.Contains("CC0", readme);
    }

    [Fact]
    public void Build_copies_public_data_and_writes_derived_files_without_changing_catalog()
    {
        var repoRoot = FindRepoRoot();
        var fixtureData = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var siteDirectory = Path.Combine(repoRoot, "site");
        var output = Path.Combine(Path.GetTempPath(), "awesome-dotnet-site-" + Guid.NewGuid().ToString("N"));
        var catalogCopy = Path.Combine(Path.GetTempPath(), "awesome-dotnet-data-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(catalogCopy);
            foreach (var file in Directory.GetFiles(Path.Combine(repoRoot, "data")))
            {
                File.Copy(file, Path.Combine(catalogCopy, Path.GetFileName(file)));
            }

            foreach (var file in new[] { "projects.json", "categories.json", "parse-report.json" })
            {
                File.Copy(Path.Combine(fixtureData, file), Path.Combine(catalogCopy, file), overwrite: true);
            }

            var before = File.ReadAllText(Path.Combine(catalogCopy, "projects.json"));
            new SiteBuilder(repoRoot, siteDirectory, catalogCopy, output).Build();
            var after = File.ReadAllText(Path.Combine(catalogCopy, "projects.json"));

            Assert.Equal(before, after);
            Assert.True(File.Exists(Path.Combine(output, "index.html")));
            Assert.True(File.Exists(Path.Combine(output, "version.txt")));
            Assert.Contains("Site version <span data-site-version>1.0.0</span>", File.ReadAllText(Path.Combine(output, "index.html")));
            Assert.True(File.Exists(Path.Combine(output, "about", "index.html")));
            Assert.True(File.Exists(Path.Combine(output, "staticwebapp.config.json")));
            Assert.True(File.Exists(Path.Combine(output, "data", "search-index.json")));
            Assert.True(File.Exists(Path.Combine(output, "README.md")));
            Assert.True(File.Exists(Path.Combine(output, "data", "projects.json")));
            Assert.True(File.Exists(Path.Combine(output, "data", "awesome-dotnet.md")));
            Assert.True(File.Exists(Path.Combine(output, "sitemap.xml")));
            Assert.True(File.Exists(Path.Combine(output, "robots.txt")));

            var sitemap = File.ReadAllText(Path.Combine(output, "sitemap.xml"));
            Assert.Contains("https://awesome-dotnet.dev/", sitemap);
            Assert.Contains("https://awesome-dotnet.dev/about/", sitemap);
            Assert.Contains("https://awesome-dotnet.dev/submit/", sitemap);
            Assert.Contains("https://awesome-dotnet.dev/files/", sitemap);
            Assert.DoesNotContain("/review/", sitemap);
            Assert.DoesNotContain("/submissions/", sitemap);
            Assert.DoesNotContain("/report/", sitemap);

            var robots = File.ReadAllText(Path.Combine(output, "robots.txt"));
            Assert.Contains("Allow: /", robots);
            Assert.Contains("Sitemap: https://awesome-dotnet.dev/sitemap.xml", robots);
            Assert.Contains("Disallow: /review/", robots);

            var catalogHtml = File.ReadAllText(Path.Combine(output, "index.html"));
            Assert.Contains("<title>Awesome .NET — Searchable catalog of .NET libraries, tools, and frameworks</title>", catalogHtml);
            Assert.Contains("Search Awesome .NET, a catalog of .NET libraries, tools, and frameworks.", catalogHtml);
            Assert.Contains("""<link rel="canonical" href="https://awesome-dotnet.dev/">""", catalogHtml);
            Assert.DoesNotContain("based on the awesome-dotnet list", catalogHtml);

            var index = JsonSerializer.Deserialize<SearchIndex>(
                File.ReadAllText(Path.Combine(output, "data", "search-index.json")),
                JsonOptions);
            Assert.NotNull(index);
            Assert.Equal(3, index!.Documents.Count);
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }

            if (Directory.Exists(catalogCopy))
            {
                Directory.Delete(catalogCopy, recursive: true);
            }
        }
    }

    [Fact]
    public void Real_catalog_build_indexes_every_committed_project()
    {
        var repoRoot = FindRepoRoot();
        var output = Path.Combine(Path.GetTempPath(), "awesome-dotnet-real-" + Guid.NewGuid().ToString("N"));

        try
        {
            new SiteBuilder(
                repoRoot,
                Path.Combine(repoRoot, "site"),
                Path.Combine(repoRoot, "data"),
                output).Build();

            var projects = JsonSerializer.Deserialize<List<ProjectRecord>>(
                File.ReadAllText(Path.Combine(repoRoot, "data", "projects.json")),
                JsonOptions);
            var index = JsonSerializer.Deserialize<SearchIndex>(
                File.ReadAllText(Path.Combine(output, "data", "search-index.json")),
                JsonOptions);

            Assert.NotNull(projects);
            Assert.NotNull(index);
            Assert.Equal(projects!.Count, index!.Documents.Count);
            Assert.All(index.Documents, doc =>
            {
                Assert.False(string.IsNullOrWhiteSpace(doc.Name));
                Assert.False(string.IsNullOrWhiteSpace(doc.Description));
                Assert.NotEmpty(doc.Categories);
            });

            var readme = File.ReadAllText(Path.Combine(output, "README.md"));
            Assert.Contains("### GUI - Framework", readme);
            Assert.Contains("# Other Lists", readme);
            Assert.Contains("# Resources", readme);
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    private static T LoadFixture<T>(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions)
            ?? throw new InvalidOperationException($"Could not read fixture {fileName}.");
    }

    private static string FindRepoRoot() => SiteBuilder.FindRepoRoot(AppContext.BaseDirectory);
}
