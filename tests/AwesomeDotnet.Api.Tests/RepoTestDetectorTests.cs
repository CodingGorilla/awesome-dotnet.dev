using AwesomeDotnet.Api;

namespace AwesomeDotnet.Api.Tests;

public class RepoTestDetectorTests
{
    [Fact]
    public void Finds_tests_from_a_test_directory_even_when_the_readme_is_silent()
    {
        var paths = new[]
        {
            "README.md",
            "src/Skanr/Skanr.csproj",
            "test/Skanr.UnitTests/Skanr.UnitTests.csproj",
            "test/Skanr.UnitTests/CodeGenerationTests.cs"
        };

        Assert.True(RepoTestDetector.TryFindTestsInPaths(paths, out var evidence));
        Assert.Equal("test/Skanr.UnitTests/Skanr.UnitTests.csproj", evidence);
        Assert.False(StabilityScorer.TestsMentioned("Skanr registers services by convention."));
    }

    [Fact]
    public void Finds_tests_from_a_test_project_file_name()
    {
        Assert.True(RepoTestDetector.LooksLikeTestPath("src/Library.Tests/Library.Tests.csproj"));
        Assert.True(RepoTestDetector.LooksLikeTestPath("Library.UnitTests.csproj"));
    }

    [Fact]
    public void Does_not_treat_unrelated_names_as_tests()
    {
        Assert.False(RepoTestDetector.LooksLikeTestPath("src/Contest/Contest.csproj"));
        Assert.False(RepoTestDetector.LooksLikeTestPath("src/Latest/Program.cs"));
        Assert.False(RepoTestDetector.LooksLikeTestPath("docs/testing.md"));
    }

    [Fact]
    public void Finds_tests_from_project_file_package_references()
    {
        const string csproj = """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
                <PackageReference Include="xunit" Version="2.9.3" />
              </ItemGroup>
            </Project>
            """;

        Assert.True(RepoTestDetector.ProjectFileIndicatesTests(csproj));
        Assert.False(RepoTestDetector.ProjectFileIndicatesTests("<Project Sdk=\"Microsoft.NET.Sdk\"></Project>"));
    }

    [Fact]
    public void Caps_project_file_fetches_and_prefers_test_named_projects()
    {
        var paths = new[]
        {
            "src/A/A.csproj",
            "src/B/B.csproj",
            "src/C/C.csproj",
            "src/D/D.csproj",
            "src/E/E.csproj",
            "src/F/F.csproj",
            "src/G/G.csproj",
            "test/App.Tests/App.Tests.csproj",
            "Directory.Build.props"
        };

        var selected = RepoTestDetector.SelectProjectFilesToFetch(paths);
        Assert.Equal(RepoTestDetector.MaxProjectFilesToFetch, selected.Count);
        Assert.Equal("test/App.Tests/App.Tests.csproj", selected[0]);
        Assert.Contains("Directory.Build.props", selected);
    }

    [Fact]
    public void Notes_codecov_config_without_inventing_a_percentage()
    {
        Assert.True(RepoTestDetector.TryFindCoverageReporting(["codecov.yml", "src/App.csproj"], "No numbers here.", out var evidence));
        Assert.Equal("codecov.yml", evidence);
        Assert.Null(StabilityScorer.TryReadCoverage("Coverage is reported on codecov."));
    }
}
