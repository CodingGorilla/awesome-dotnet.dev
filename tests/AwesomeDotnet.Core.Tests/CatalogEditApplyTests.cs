using AwesomeDotnet.Core;

namespace AwesomeDotnet.Core.Tests;

public sealed class CatalogEditApplyTests
{
    [Fact]
    public void ApplyListingEdit_UpdatesListingFieldsAndKeepsHealth()
    {
        var project = new ProjectRecord
        {
            Id = "sample",
            Name = "Old name",
            Url = "https://example.com/old",
            OriginalUrl = "https://example.com/old",
            NormalizedRepo = null,
            Description = "Old description",
            CategoryIds = ["api"],
            Tags = ["Source Available", "Free"],
            Status = ListingStatus.Listed,
            Maintenance = MaintenanceStatus.Active,
            Health = new HealthEvidence
            {
                ConsecutiveFailures = 2,
                LastCheckedAt = "2026-12-01T00:00:00Z",
                HttpStatus = 200,
                Notes = "keep me"
            }
        };

        PublishCatalog.ApplyListingEdit(project, new CatalogEditRecord
        {
            Id = "edit1",
            ProjectId = "sample",
            Name = "New name",
            Description = "New description",
            CategoryIds = ["testing"],
            Tags = ["Source Available", "$"],
            Url = "https://github.com/owner/repo",
            ListingStatus = ListingStatus.Archived,
            EditedBy = "Mark",
            CreatedAt = "2026-12-24T00:00:00Z",
            UpdatedAt = "2026-12-24T00:00:00Z"
        });

        Assert.Equal("New name", project.Name);
        Assert.Equal("New description", project.Description);
        Assert.Equal(["testing"], project.CategoryIds);
        Assert.Equal(["Source Available", "$"], project.Tags);
        Assert.Equal("https://github.com/owner/repo", project.Url);
        Assert.Equal(ListingStatus.Archived, project.Status);
        Assert.Equal("https://example.com/old", project.OriginalUrl);
        Assert.Equal("github:owner/repo", project.NormalizedRepo);
        Assert.Equal(MaintenanceStatus.Active, project.Maintenance);
        Assert.Equal(2, project.Health.ConsecutiveFailures);
        Assert.Equal("2026-12-01T00:00:00Z", project.Health.LastCheckedAt);
        Assert.Equal(200, project.Health.HttpStatus);
        Assert.Equal("keep me", project.Health.Notes);
    }

    [Fact]
    public void ApplyPendingEdits_RemovesEntriesMarkedForDeletion()
    {
        var keep = SampleProject("keep");
        var drop = SampleProject("drop");
        var projects = new List<ProjectRecord> { keep, drop };

        var applied = PublishCatalog.ApplyPendingEdits(projects,
        [
            new CatalogEditRecord
            {
                Id = "edit-delete",
                ProjectId = "drop",
                Name = "Renamed drop",
                Description = "Changed description",
                CategoryIds = ["testing"],
                Url = "https://example.com/drop",
                ListingStatus = ListingStatus.Dead,
                Delete = true,
                EditedBy = "Mark",
                CreatedAt = "2026-12-24T00:00:00Z",
                UpdatedAt = "2026-12-24T00:00:00Z"
            }
        ]);

        Assert.Equal(1, applied);
        Assert.Equal(["keep"], projects.Select(project => project.Id).ToArray());
        Assert.Equal("keep", projects[0].Name);
    }

    [Fact]
    public void ListingFields_Restore_KeepsEditedListingValues()
    {
        var project = new ProjectRecord
        {
            Id = "sample",
            Name = "Edited name",
            Url = "https://example.com/edited",
            OriginalUrl = "https://example.com/original",
            Description = "Edited description",
            CategoryIds = ["testing"],
            Status = ListingStatus.Dead,
            Maintenance = MaintenanceStatus.Unknown,
            Health = new HealthEvidence { ConsecutiveFailures = 3 }
        };

        var listing = ListingFields.From(project);
        project.Name = "Recheck overwrite";
        project.Description = "Recheck overwrite";
        project.CategoryIds = ["api"];
        project.Url = "https://example.com/recheck";
        listing.Restore(project);

        Assert.Equal("Edited name", project.Name);
        Assert.Equal("Edited description", project.Description);
        Assert.Equal(["testing"], project.CategoryIds);
        Assert.Equal("https://example.com/edited", project.Url);
        Assert.Equal(ListingStatus.Dead, project.Status);
        Assert.Equal(3, project.Health.ConsecutiveFailures);
    }

    private static ProjectRecord SampleProject(string id) => new()
    {
        Id = id,
        Name = id,
        Url = $"https://example.com/{id}",
        OriginalUrl = $"https://example.com/{id}",
        Description = $"{id} description",
        CategoryIds = ["api"],
        Status = ListingStatus.Listed,
        Maintenance = MaintenanceStatus.Unknown,
        Health = new HealthEvidence()
    };
}
