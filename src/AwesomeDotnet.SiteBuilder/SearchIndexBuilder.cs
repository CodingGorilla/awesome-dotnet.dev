namespace AwesomeDotnet.SiteBuilder;

public static class SearchIndexBuilder
{
    public static readonly string[] IndexedFields = ["name", "description", "categories", "tags", "owner"];

    public static SearchIndex Build(IReadOnlyList<ProjectRecord> projects, IReadOnlyList<CategoryRecord> categories)
    {
        var categoryNames = categories.ToDictionary(c => c.Id, c => c.Name, StringComparer.OrdinalIgnoreCase);

        var documents = projects
            .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
            .Select(project => new SearchDocument
            {
                Id = project.Id,
                Name = project.Name,
                Url = project.Url,
                Description = CatalogDescription.StripBracketTags(project.Description),
                CategoryIds = [.. project.CategoryIds],
                Categories = project.CategoryIds
                    .Select(id => categoryNames.TryGetValue(id, out var name) ? name : id)
                    .ToList(),
                Tags = [.. project.Tags],
                Owner = RepoOwner.FromProject(project),
                NormalizedRepo = project.NormalizedRepo,
                Status = project.Status,
                Maintenance = project.Maintenance,
                Archived = project.Status == "archived" || project.Health.RepoArchived == true,
                AddedAt = project.AddedAt,
                SourceLine = project.SourceLine
            })
            .ToList();

        return new SearchIndex
        {
            GeneratedFrom = "data/projects.json",
            Fields = IndexedFields,
            Documents = documents
        };
    }
}
