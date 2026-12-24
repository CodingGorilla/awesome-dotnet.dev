namespace AwesomeDotnet.Api.Tests;

public sealed class SubmissionDenyListTests
{
    [Fact]
    public void Login_match_is_case_insensitive()
    {
        Assert.True(SubmissionDenyList.IsDeniedLogin("OctoCat", ["octocat"]));
        Assert.False(SubmissionDenyList.IsDeniedLogin("octocat", ["someone-else"]));
    }

    [Fact]
    public void GitHub_urls_match_by_normalized_repo()
    {
        Assert.True(SubmissionDenyList.Matches(
            "https://www.github.com/Owner/Repo.git",
            "https://github.com/owner/repo"));
    }

    [Fact]
    public void Nuget_urls_match_by_package_id()
    {
        Assert.True(SubmissionDenyList.Matches(
            "https://www.nuget.org/packages/Newtonsoft.Json/13.0.3",
            "https://nuget.org/packages/newtonsoft.json"));
    }

    [Fact]
    public void Other_urls_match_by_canonical_key()
    {
        Assert.True(SubmissionDenyList.Matches(
            "https://www.example.com/project/",
            "https://example.com/project"));
        Assert.False(SubmissionDenyList.Matches(
            "https://example.com/other",
            "https://example.com/project"));
    }
}
