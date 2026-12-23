using System.Text;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.SiteBuilder;

public static partial class ReadmeGenerator
{
    public const string SnapshotCommit = "dfff3b82";
    public const string SnapshotCommitFull = "dfff3b828881f991142d7b0eb7e574fcc51d7f71";

    public static string Generate(
        IReadOnlyList<ProjectRecord> projects,
        IReadOnlyList<CategoryRecord> categories,
        ParseReport parseReport)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Awesome .NET!");
        builder.AppendLine();
        builder.AppendLine("A curated list of awesome .NET libraries, tools, frameworks, and software.");
        builder.AppendLine();
        builder.AppendLine("This README is generated from the awesome-dotnet.dev catalog so the data stays public and portable.");
        builder.AppendLine();
        builder.AppendLine($"Based on [awesome-dotnet](https://github.com/quozd/awesome-dotnet) by Vitali Fokin and contributors, released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). Snapshot commit [`{SnapshotCommit}`](https://github.com/quozd/awesome-dotnet/commit/{SnapshotCommitFull}).");
        builder.AppendLine();
        builder.AppendLine("This generated list is not affiliated with or endorsed by the original maintainers. The catalog data is released under CC0 1.0.");
        builder.AppendLine();
        builder.AppendLine("# License");
        builder.AppendLine();
        builder.AppendLine("[![CC0](https://licensebuttons.net/p/zero/1.0/88x31.png)](https://creativecommons.org/publicdomain/zero/1.0/)");
        builder.AppendLine();
        builder.AppendLine("To the extent possible under law, the contributors have waived all copyright and related or neighboring rights to this catalog data.");
        builder.AppendLine();
        builder.AppendLine("# Table of Contents");
        builder.AppendLine();

        var ordered = categories.OrderBy(c => c.Order).ToList();
        foreach (var category in ordered.Where(c => c.ParentId is null))
        {
            builder.AppendLine($"* [{category.Name}](#{Anchor(category.Name)})");
            foreach (var child in ordered.Where(c => string.Equals(c.ParentId, category.Id, StringComparison.OrdinalIgnoreCase)))
            {
                builder.AppendLine($"  * [{child.Name}](#{Anchor(child.Name)})");
            }
        }

        builder.AppendLine("* [Other Lists](#other-lists)");
        builder.AppendLine("* [Resources](#resources)");
        builder.AppendLine();

        var projectsByCategory = projects
            .SelectMany(project => project.CategoryIds.Select(categoryId => (categoryId, project)))
            .GroupBy(pair => pair.categoryId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Select(pair => pair.project)
                    .OrderBy(project => project.SourceLine)
                    .ThenBy(project => project.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        foreach (var category in ordered)
        {
            if (category.ParentId is null)
            {
                builder.AppendLine($"## {category.Name}");
            }
            else
            {
                builder.AppendLine($"### {category.Name}");
            }

            builder.AppendLine();

            if (!string.IsNullOrWhiteSpace(category.Description))
            {
                builder.AppendLine(category.Description);
                builder.AppendLine();
            }

            if (projectsByCategory.TryGetValue(category.Id, out var entries))
            {
                foreach (var project in entries)
                {
                    builder.AppendLine(FormatEntry(project));
                }

                builder.AppendLine();
            }
        }

        WriteLinkSection(builder, "Other Lists", parseReport.OtherLists);
        WriteLinkSection(builder, "Resources", parseReport.Resources);

        return builder.ToString();
    }

    public static string FormatEntry(ProjectRecord project)
    {
        var description = string.IsNullOrWhiteSpace(project.Description)
            ? string.Empty
            : $" - {project.Description.Trim()}";
        return $"* [{project.Name}]({project.Url}){description}";
    }

    public static string Anchor(string heading)
    {
        var slug = heading.Trim().ToLowerInvariant();
        slug = NonAnchorChars().Replace(slug, string.Empty);
        slug = Whitespace().Replace(slug, "-");
        return slug;
    }

    private static void WriteLinkSection(StringBuilder builder, string heading, IReadOnlyList<LinkSectionItem> items)
    {
        builder.AppendLine($"# {heading}");
        builder.AppendLine();
        foreach (var item in items)
        {
            var description = string.IsNullOrWhiteSpace(item.Description)
                ? string.Empty
                : $" - {item.Description.Trim()}";
            builder.AppendLine($"* [{item.Name}]({item.Url}){description}");
        }

        builder.AppendLine();
    }

    [GeneratedRegex(@"[^\w\- ]+", RegexOptions.CultureInvariant)]
    private static partial Regex NonAnchorChars();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
