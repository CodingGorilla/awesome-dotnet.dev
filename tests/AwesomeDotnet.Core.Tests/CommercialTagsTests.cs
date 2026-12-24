using AwesomeDotnet.Core;

namespace AwesomeDotnet.Core.Tests;

public sealed class CommercialTagsTests
{
    [Fact]
    public void Merge_AddsCheckedStandardTagsAndKeepsOtherExistingTags()
    {
        var merged = CommercialTags.Merge(
            ["Source Available", "Free", "Free Tier"],
            ["$", "Free for non-commercial use"]);

        Assert.Equal(["Source Available", "Free Tier", "$", "Free for non-commercial use"], merged);
    }

    [Fact]
    public void Merge_UncheckingRemovesOnlyThatStandardTag()
    {
        var merged = CommercialTags.Merge(
            ["$", "Proprietary", "Free for OSS"],
            ["Proprietary"]);

        Assert.Equal(["Proprietary"], merged);
    }
}
