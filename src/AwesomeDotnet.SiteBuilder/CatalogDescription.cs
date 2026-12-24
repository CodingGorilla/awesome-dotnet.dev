using System.Text;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.SiteBuilder;

public static class CatalogDescription
{
    private static readonly HashSet<string> KnownTags = new(StringComparer.Ordinal)
    {
        "$",
        "Commercial",
        "Connects to Proprietary Service",
        "Free",
        "Free Edition",
        "Free for Individuals and Small Businesses",
        "Free for non-commercial use",
        "Free for OSS",
        "Free for Public/OSS",
        "Free for single-deployment/non-SaaS",
        "Free Lite version",
        "Free Lite versions",
        "Free Tier",
        "Free Trial available",
        "Free trial available",
        "Free version available",
        "Proprietary",
        "Source Available"
    };

    public static string StripBracketTags(string? description)
    {
        if (string.IsNullOrEmpty(description))
        {
            return description ?? "";
        }

        var builder = new StringBuilder(description.Length);
        var index = 0;
        while (index < description.Length)
        {
            if (TryReadTagGroup(description, index, out var length))
            {
                index += length;
                continue;
            }

            builder.Append(description[index]);
            index++;
        }

        return Cleanup(builder.ToString());
    }

    private static bool TryReadTagGroup(string text, int start, out int length)
    {
        length = 0;
        var index = start;
        var bold = false;
        if (index + 1 < text.Length && text[index] == '*' && text[index + 1] == '*')
        {
            bold = true;
            index += 2;
        }

        var tagsRead = 0;
        while (index < text.Length && text[index] == '[')
        {
            if (!TryReadKnownTag(text, index, out var tagLength))
            {
                return false;
            }

            index += tagLength;
            tagsRead++;
        }

        if (tagsRead == 0)
        {
            return false;
        }

        if (bold)
        {
            if (index + 1 >= text.Length || text[index] != '*' || text[index + 1] != '*')
            {
                return false;
            }

            index += 2;
        }

        length = index - start;
        return true;
    }

    private static bool TryReadKnownTag(string text, int start, out int length)
    {
        length = 0;
        if (start >= text.Length || text[start] != '[')
        {
            return false;
        }

        if (start + 1 < text.Length && text[start + 1] == '[')
        {
            var closeInner = text.IndexOf(']', start + 2);
            if (closeInner < 0 || closeInner + 1 >= text.Length || text[closeInner + 1] != '(')
            {
                return false;
            }

            var closeUrl = text.IndexOf(')', closeInner + 2);
            if (closeUrl < 0 || closeUrl + 1 >= text.Length || text[closeUrl + 1] != ']')
            {
                return false;
            }

            var linkedTag = text[(start + 2)..closeInner];
            if (!KnownTags.Contains(linkedTag))
            {
                return false;
            }

            length = closeUrl + 2 - start;
            return true;
        }

        var close = text.IndexOf(']', start + 1);
        if (close < 0)
        {
            return false;
        }

        var tag = text[(start + 1)..close];
        if (!KnownTags.Contains(tag))
        {
            return false;
        }

        length = close + 1 - start;
        return true;
    }

    private static string Cleanup(string text)
    {
        var cleaned = Regex.Replace(text, @"[ \t]{2,}", " ");
        cleaned = Regex.Replace(cleaned, @"\s+and\s*$", "", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"\s+([.,;:])", "$1");
        return cleaned.Trim();
    }
}
