namespace AwesomeDotnet.Api;

public sealed class ListingStandards
{
    public const string CurrentVersion = "2026-12-24.1";

    public ListingStandards(SubmissionSettings settings)
    {
        var path = ResolvePath(settings.ListingStandardsPath);
        Text = File.ReadAllText(path);
        Version = ReadVersion(Text) ?? CurrentVersion;
    }

    public string Version { get; }
    public string Text { get; }

    private static string? ReadVersion(string text)
    {
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("Version:", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed["Version:".Length..].Trim().Trim('`');
            }
        }

        return null;
    }

    private static string ResolvePath(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "standards", "listing-standards.md"),
            Path.Combine(Directory.GetCurrentDirectory(), "standards", "listing-standards.md"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "listing-standards.md")),
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "docs", "listing-standards.md"))
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("Listing standards document was not found. Set LISTING_STANDARDS_PATH.");
    }
}
