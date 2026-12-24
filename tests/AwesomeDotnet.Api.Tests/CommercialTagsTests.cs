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
        Assert.Equal("Tags must be chosen from the standard commercial tag checkboxes.", error);
    }

    [Fact]
    public void TryNormalize_AcceptsTheFiveStoredTagValues()
    {
        var ok = CommercialTags.TryNormalize(
            ["$", "Proprietary", "Free", "Free for OSS", "Free for non-commercial use"],
            out var tags,
            out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.Equal(CommercialTags.All, tags);
    }
}
