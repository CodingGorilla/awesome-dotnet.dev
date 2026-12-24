using AwesomeDotnet.Api;

namespace AwesomeDotnet.Api.Tests;

public sealed class CommercialTagsTests
{
    [Fact]
    public void TryNormalize_RejectsFreeFormTags()
    {
        var ok = CommercialTags.TryNormalize(["$", "Made up tag"], out var tags, out var error);

        Assert.False(ok);
        Assert.Empty(tags);
        Assert.Equal("Tags must be chosen from the catalog tag list.", error);
    }

    [Fact]
    public void TryNormalize_AcceptsAllowedCatalogTags()
    {
        var ok = CommercialTags.TryNormalize(
            ["$", "Proprietary", "Free", "Free for OSS", "Free Lite versions"],
            out var tags,
            out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(["$", "Proprietary", "Free", "Free for OSS", "Free Lite version"], tags);
    }

    [Fact]
    public void TryNormalize_RejectsMoreThanFiveTags()
    {
        var ok = CommercialTags.TryNormalize(CommercialTags.All.Take(6), out var tags, out var error);

        Assert.False(ok);
        Assert.Empty(tags);
        Assert.Equal("Choose at most 5 tags.", error);
    }
}
