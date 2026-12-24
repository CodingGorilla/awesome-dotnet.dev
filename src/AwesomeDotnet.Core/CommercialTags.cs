namespace AwesomeDotnet.Core;

public static class CommercialTags
{
    public const string Commercial = "$";
    public const string Proprietary = "Proprietary";
    public const string Free = "Free";
    public const string FreeForOss = "Free for OSS";
    public const string FreeForNonCommercial = "Free for non-commercial use";
    public const string FreeLiteVersion = "Free Lite version";
    public const string FreeTrialAvailable = "Free trial available";
    public const int MaxSelected = 5;

    public static readonly string[] All =
    [
        Commercial,
        "Connects to Proprietary Service",
        Free,
        "Free Edition",
        "Free for Individuals and Small Businesses",
        FreeForNonCommercial,
        FreeForOss,
        "Free for Public/OSS",
        "Free for single-deployment/non-SaaS",
        FreeLiteVersion,
        "Free Tier",
        FreeTrialAvailable,
        "Free version available",
        Proprietary,
        "Source Available"
    ];

    public static bool IsAllowed(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) && All.Contains(tag, StringComparer.Ordinal);

    public static bool IsStandard(string? tag) => IsAllowed(tag);

    public static string Canonicalize(string tag) => tag switch
    {
        "Free Lite versions" => FreeLiteVersion,
        "Free Trial available" => FreeTrialAvailable,
        _ => tag
    };

    public static List<string> Merge(IEnumerable<string>? existing, IEnumerable<string>? selected)
    {
        _ = existing;
        return Normalize(selected);
    }

    public static List<string> Normalize(IEnumerable<string>? selected)
    {
        var result = new List<string>();
        foreach (var raw in selected ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var tag = Canonicalize(raw.Trim());
            if (!IsAllowed(tag) || result.Contains(tag, StringComparer.Ordinal))
            {
                continue;
            }

            result.Add(tag);
        }

        return result;
    }
}
