namespace AwesomeDotnet.Api;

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

    public static bool IndicatesCommercial(IEnumerable<string>? tags) =>
        tags?.Any(tag => tag is Commercial or Proprietary or FreeForOss or FreeForNonCommercial
            or "Connects to Proprietary Service"
            or "Free Edition"
            or "Free for Individuals and Small Businesses"
            or "Free for Public/OSS"
            or "Free for single-deployment/non-SaaS"
            or FreeLiteVersion
            or "Free Tier"
            or FreeTrialAvailable
            or "Free version available"
            or "Source Available") == true;

    public static bool TryNormalize(IEnumerable<string>? requested, out List<string> tags, out string? error)
    {
        tags = [];
        error = null;
        if (requested is null)
        {
            return true;
        }

        foreach (var raw in requested)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var tag = Canonicalize(raw.Trim());
            if (!IsAllowed(tag))
            {
                tags = [];
                error = "Tags must be chosen from the catalog tag list.";
                return false;
            }

            if (!tags.Contains(tag, StringComparer.Ordinal))
            {
                tags.Add(tag);
            }
        }

        if (tags.Count > MaxSelected)
        {
            tags = [];
            error = $"Choose at most {MaxSelected} tags.";
            return false;
        }

        return true;
    }

    public static List<string> Merge(IEnumerable<string>? existing, IEnumerable<string>? selected)
    {
        _ = existing;
        TryNormalize(selected, out var tags, out _);
        return tags;
    }
}
