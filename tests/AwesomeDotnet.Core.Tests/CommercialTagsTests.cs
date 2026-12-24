using AwesomeDotnet.Core;

namespace AwesomeDotnet.Core.Tests;

public sealed class CommercialTagsTests
{
    [Fact]
    public void Merge_UsesTheSelectedAllowedTags()
    {
        var merged = CommercialTags.Merge(
            ["Source Available", "Free", "Free Tier"],
            ["$", "Free for non-commercial use"]);

        Assert.Equal(["$", "Free for non-commercial use"], merged);
    }

    [Fact]
    public void Canonicalize_CollapsesDuplicateSpellings()
    {
        Assert.Equal("Free Lite version", CommercialTags.Canonicalize("Free Lite versions"));
        Assert.Equal("Free trial available", CommercialTags.Canonicalize("Free Trial available"));
        Assert.Contains("Free Lite version", CommercialTags.All);
        Assert.Contains("Free trial available", CommercialTags.All);
        Assert.DoesNotContain("Free Lite versions", CommercialTags.All);
        Assert.DoesNotContain("Free Trial available", CommercialTags.All);
    }
}
