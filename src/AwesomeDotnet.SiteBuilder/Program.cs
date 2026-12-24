using AwesomeDotnet.SiteBuilder;

var repoRoot = SiteBuilder.FindRepoRoot(Directory.GetCurrentDirectory());
var siteDirectory = Path.Combine(repoRoot, "site");
var dataDirectory = Path.Combine(repoRoot, "data");
var outputDirectory = Path.Combine(repoRoot, "dist");

for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--help":
        case "-h":
            Console.WriteLine("""
                Build the static awesome-dotnet.dev site from the committed catalog JSON.

                Usage:
                  dotnet run --project src/AwesomeDotnet.SiteBuilder -- [options]

                Options:
                  --data <dir>     Catalog JSON directory (default: <repo>/data)
                  --site <dir>     Static site source directory (default: <repo>/site)
                  --output <dir>   Output directory (default: <repo>/dist)
                  --help           Show this help

                The builder reads the existing JSON files. It does not run the crawler
                and does not contact GitHub or other external sites. It writes sitemap.xml,
                robots.txt, and public page titles, descriptions, and canonical URLs.
                """);
            return 0;
        case "--data" when i + 1 < args.Length:
            dataDirectory = Path.GetFullPath(args[++i]);
            break;
        case "--site" when i + 1 < args.Length:
            siteDirectory = Path.GetFullPath(args[++i]);
            break;
        case "--output" when i + 1 < args.Length:
            outputDirectory = Path.GetFullPath(args[++i]);
            break;
        default:
            Console.Error.WriteLine($"Unknown argument: {args[i]}");
            return 1;
    }
}

try
{
    var builder = new SiteBuilder(repoRoot, siteDirectory, dataDirectory, outputDirectory);
    builder.Build();
    Console.WriteLine($"Wrote static site to {outputDirectory}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
