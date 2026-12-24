using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.SiteBuilder;

public static class SiteSeo
{
    public const string BaseUrl = "https://awesome-dotnet.dev";

    public static readonly PublicPage[] PublicPages =
    [
        new(
            "/",
            "index.html",
            "Awesome .NET — Searchable catalog of .NET libraries, tools, and frameworks",
            "Search Awesome .NET, a catalog of .NET libraries, tools, and frameworks. Find projects by name, description, category, tags, and repository owner."),
        new(
            "/about/",
            Path.Combine("about", "index.html"),
            "About Awesome .NET — Independent catalog of .NET libraries and tools",
            "About Awesome .NET, a searchable catalog of .NET libraries, tools, and frameworks. Includes catalog notes, attribution, and the CC0 license."),
        new(
            "/submit/",
            Path.Combine("submit", "index.html"),
            "Submit a .NET project · Awesome .NET",
            "Qualifications and GitHub sign-in steps for submitting a new .NET library, tool, or framework to the Awesome .NET catalog."),
        new(
            "/submit/form/",
            Path.Combine("submit", "form", "index.html"),
            "Submit a project form · Awesome .NET",
            "Submit a new .NET project to the Awesome .NET catalog. GitHub sign-in is required."),
        new(
            "/files/",
            Path.Combine("files", "index.html"),
            "Public catalog data · Awesome .NET",
            "Download Awesome .NET public catalog files, including project JSON, categories, the search index, and a generated Markdown list.")
    ];

    private static readonly Regex TitlePattern = new(
        @"<title>.*?</title>",
        RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static readonly Regex DescriptionPattern = new(
        @"<meta name=""description"" content=""[^""]*"">",
        RegexOptions.CultureInvariant);

    private static readonly Regex CanonicalPattern = new(
        @"<link rel=""canonical"" href=""[^""]*"">",
        RegexOptions.CultureInvariant);

    public static void Apply(string outputDirectory)
    {
        foreach (var page in PublicPages)
        {
            var path = Path.Combine(outputDirectory, page.RelativeHtmlPath);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Public page HTML is missing: {path}");
            }

            var html = File.ReadAllText(path);
            File.WriteAllText(path, ApplyToHtml(html, page), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        File.WriteAllText(
            Path.Combine(outputDirectory, "sitemap.xml"),
            BuildSitemap(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(
            Path.Combine(outputDirectory, "robots.txt"),
            BuildRobotsTxt(),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string CanonicalUrl(PublicPage page) =>
        page.Path == "/" ? BaseUrl + "/" : BaseUrl + page.Path;

    public static string BuildSitemap()
    {
        var builder = new StringBuilder();
        builder.AppendLine("""<?xml version="1.0" encoding="UTF-8"?>""");
        builder.AppendLine("""<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">""");
        foreach (var page in PublicPages)
        {
            builder.AppendLine("  <url>");
            builder.Append("    <loc>");
            builder.Append(CanonicalUrl(page));
            builder.AppendLine("</loc>");
            builder.AppendLine("  </url>");
        }

        builder.AppendLine("</urlset>");
        return builder.ToString();
    }

    public static string BuildRobotsTxt() =>
        """
        User-agent: *
        Allow: /
        Disallow: /review/
        Disallow: /submissions/
        Disallow: /report/
        Disallow: /api/
        Sitemap: https://awesome-dotnet.dev/sitemap.xml

        """;

    internal static string ApplyToHtml(string html, PublicPage page)
    {
        var title = $"<title>{WebUtility.HtmlEncode(page.Title)}</title>";
        var description = $"""<meta name="description" content="{WebUtility.HtmlEncode(page.Description)}">""";
        var canonical = $"""<link rel="canonical" href="{CanonicalUrl(page)}">""";

        if (!TitlePattern.IsMatch(html))
        {
            throw new InvalidOperationException($"Public page is missing a title: {page.RelativeHtmlPath}");
        }

        if (!DescriptionPattern.IsMatch(html))
        {
            throw new InvalidOperationException($"Public page is missing a meta description: {page.RelativeHtmlPath}");
        }

        html = TitlePattern.Replace(html, title, 1);
        html = DescriptionPattern.Replace(html, description, 1);

        if (CanonicalPattern.IsMatch(html))
        {
            return CanonicalPattern.Replace(html, canonical, 1);
        }

        return DescriptionPattern.Replace(html, description + Environment.NewLine + "  " + canonical, 1);
    }

    public sealed record PublicPage(string Path, string RelativeHtmlPath, string Title, string Description);
}
