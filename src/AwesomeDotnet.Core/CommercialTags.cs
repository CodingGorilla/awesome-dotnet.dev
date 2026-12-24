namespace AwesomeDotnet.Core;

public static class CommercialTags
{
    public const string Commercial = "$";
    public const string Proprietary = "Proprietary";
    public const string Free = "Free";
    public const string FreeForOss = "Free for OSS";
    public const string FreeForNonCommercial = "Free for non-commercial use";

    public static readonly string[] All =
    [
        Commercial,
        Proprietary,
        Free,
        FreeForOss,
        FreeForNonCommercial
    ];

    public static bool IsStandard(string? tag) =>
        !string.IsNullOrWhiteSpace(tag) && All.Contains(tag, StringComparer.Ordinal);

    public static List<string> Merge(IEnumerable<string>? existing, IEnumerable<string>? selectedStandard)
    {
        var selected = (selectedStandard ?? [])
            .Where(IsStandard)
            .ToHashSet(StringComparer.Ordinal);
        var result = new List<string>();

        foreach (var tag in existing ?? [])
        {
            if (string.IsNullOrWhiteSpace(tag) || result.Contains(tag, StringComparer.Ordinal))
            {
                continue;
            }

            if (IsStandard(tag))
            {
                if (selected.Contains(tag))
                {
                    result.Add(tag);
                }

                continue;
            }

            result.Add(tag);
        }

        foreach (var tag in All)
        {
            if (selected.Contains(tag) && !result.Contains(tag, StringComparer.Ordinal))
            {
                result.Add(tag);
            }
        }

        return result;
    }
}
