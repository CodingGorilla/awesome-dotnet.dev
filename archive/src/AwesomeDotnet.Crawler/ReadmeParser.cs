using System.Text;
using System.Text.RegularExpressions;

namespace AwesomeDotnet.Crawler;

public static partial class ReadmeParser
{
    private static readonly HashSet<string> ExcludedUrlKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        UrlNormalizer.CanonicalUrlKey("https://stackoverflow.com/questions/4678178/style-guide-for-c"),
        UrlNormalizer.CanonicalUrlKey("https://docs.microsoft.com/en-us/dotnet/csharp/programming-guide/inside-a-program/coding-conventions")
    };

    public static ParsedReadme Parse(string markdown)
    {
        var result = new ParsedReadme();
        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        var inCategories = false;
        string? currentCategoryId = null;
        string section = "preamble";
        ParsedEntry? pending = null;
        var categoryOrder = 0;
        string? currentParentId = null;
        var usedCategoryIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void FlushPending()
        {
            if (pending is null)
            {
                return;
            }

            pending.Description = CollapseWhitespace(pending.Description);
            pending.Tags = ExtractTags(pending.Description);
            result.Entries.Add(pending);
            pending = null;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var lineNumber = i + 1;
            var raw = lines[i];
            var trimmed = raw.Trim();

            if (trimmed.StartsWith("# ", StringComparison.Ordinal) && !trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                FlushPending();
                var heading = trimmed[2..].Trim();
                if (heading.Equals("Other Lists", StringComparison.OrdinalIgnoreCase))
                {
                    section = "other-lists";
                    inCategories = false;
                    currentCategoryId = null;
                    continue;
                }

                if (heading.Equals("Resources", StringComparison.OrdinalIgnoreCase))
                {
                    section = "resources";
                    inCategories = false;
                    currentCategoryId = null;
                    continue;
                }

                if (inCategories)
                {
                    section = "after";
                    inCategories = false;
                    currentCategoryId = null;
                }

                continue;
            }

            if (trimmed.StartsWith("## ", StringComparison.Ordinal) && !trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushPending();
                inCategories = true;
                section = "categories";
                var name = trimmed[3..].Trim();
                var id = UniqueId(UrlNormalizer.Slugify(name), usedCategoryIds);
                result.Categories.Add(new CategoryRecord
                {
                    Id = id,
                    Name = name,
                    ParentId = null,
                    Order = categoryOrder++
                });
                currentCategoryId = id;
                currentParentId = id;
                continue;
            }

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushPending();
                inCategories = true;
                section = "categories";
                var name = trimmed[4..].Trim();
                var id = UniqueId(UrlNormalizer.Slugify(name), usedCategoryIds);
                result.Categories.Add(new CategoryRecord
                {
                    Id = id,
                    Name = name,
                    ParentId = currentParentId,
                    Order = categoryOrder++
                });
                currentCategoryId = id;
                continue;
            }

            if (section is "other-lists" or "resources")
            {
                if (TryParseListItem(raw, out var item, out _, out _))
                {
                    var link = new LinkSectionItem
                    {
                        Name = item.Name,
                        Url = item.Url,
                        Description = item.Description,
                        SourceLine = lineNumber
                    };
                    if (section == "other-lists")
                    {
                        result.OtherLists.Add(link);
                    }
                    else
                    {
                        result.Resources.Add(link);
                    }
                }
                else if (!string.IsNullOrWhiteSpace(trimmed) && trimmed.StartsWith('*'))
                {
                    result.Problems.Add(new ParseIssue
                    {
                        Line = lineNumber,
                        Kind = "unparsed-link-section",
                        Message = $"Could not parse {section} item.",
                        Raw = raw
                    });
                }

                continue;
            }

            if (!inCategories)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                FlushPending();
                continue;
            }

            if (IsListItem(raw))
            {
                FlushPending();
                if (currentCategoryId is null)
                {
                    result.Problems.Add(new ParseIssue
                    {
                        Line = lineNumber,
                        Kind = "entry-without-category",
                        Message = "List item appeared before any category heading.",
                        Raw = raw
                    });
                    continue;
                }

                if (!TryParseListItem(raw, out var parsed, out var recoveries, out var problem))
                {
                    result.Problems.Add(problem ?? new ParseIssue
                    {
                        Line = lineNumber,
                        Kind = "unparsed-entry",
                        Message = "Could not parse list item as a project entry.",
                        Raw = raw
                    });
                    continue;
                }

                foreach (var recovery in recoveries)
                {
                    recovery.Line = lineNumber;
                    recovery.Raw ??= raw;
                    result.Recoveries.Add(recovery);
                }

                parsed.CategoryId = currentCategoryId;
                parsed.SourceLine = lineNumber;
                parsed.Indented = raw.StartsWith(' ') || raw.StartsWith('\t');
                if (parsed.Indented)
                {
                    result.Notes.Add(new ParseIssue
                    {
                        Line = lineNumber,
                        Kind = "indented-entry",
                        Message = $"Imported indented entry '{parsed.Name}'.",
                        Raw = raw
                    });
                }

                pending = parsed;
                continue;
            }

            if (pending is not null)
            {
                pending.Description = string.IsNullOrWhiteSpace(pending.Description)
                    ? trimmed
                    : pending.Description + " " + trimmed;
                result.Notes.Add(new ParseIssue
                {
                    Line = lineNumber,
                    Kind = "continued-description",
                    Message = $"Appended continuation line to '{pending.Name}'.",
                    Raw = raw
                });
                continue;
            }

            if (trimmed.StartsWith("**", StringComparison.Ordinal) && trimmed.Contains("**", StringComparison.Ordinal))
            {
                result.Notes.Add(new ParseIssue
                {
                    Line = lineNumber,
                    Kind = "section-label",
                    Message = "Non-entry label inside a category; kept as a note.",
                    Raw = raw
                });
                continue;
            }

            result.Problems.Add(new ParseIssue
            {
                Line = lineNumber,
                Kind = "unparsed-line",
                Message = "Line inside a category was not a heading, entry, or continuation.",
                Raw = raw
            });
        }

        FlushPending();
        return result;
    }

    public static bool IsExcluded(ParsedEntry entry) =>
        ExcludedUrlKeys.Contains(UrlNormalizer.CanonicalUrlKey(entry.Url));

    public static List<string> ExtractTags(string description)
    {
        var tags = new List<string>();
        foreach (Match match in BoldSegment().Matches(description))
        {
            var inner = match.Groups[1].Value;
            foreach (Match tag in TagToken().Matches(inner))
            {
                var value = tag.Groups[1].Success ? tag.Groups[1].Value : tag.Groups[2].Value;
                value = value.Trim();
                if (value.Length == 0)
                {
                    continue;
                }

                if (!tags.Contains(value, StringComparer.Ordinal))
                {
                    tags.Add(value);
                }
            }
        }

        return tags;
    }

    private static bool IsListItem(string raw)
    {
        var i = 0;
        while (i < raw.Length && (raw[i] == ' ' || raw[i] == '\t'))
        {
            i++;
        }

        return i < raw.Length && raw[i] == '*' && i + 1 < raw.Length && raw[i + 1] == ' ';
    }

    private static bool TryParseListItem(
        string raw,
        out ParsedEntry entry,
        out List<ParseIssue> recoveries,
        out ParseIssue? problem)
    {
        recoveries = [];
        problem = null;
        entry = null!;

        var content = raw.Trim();
        if (!content.StartsWith("* ", StringComparison.Ordinal))
        {
            return false;
        }

        content = content[2..].TrimStart();
        if (!TryParseMarkdownLink(content, out var name, out var url, out var rest, out var linkRecoveries))
        {
            problem = new ParseIssue
            {
                Line = 0,
                Kind = "unparsed-entry",
                Message = "List item did not contain a recoverable name and URL.",
                Raw = raw
            };
            return false;
        }

        recoveries.AddRange(linkRecoveries);
        var originalUrl = url;
        var fixedUrl = UrlNormalizer.FixUrl(url);
        if (UrlNormalizer.UrlWasFixed(originalUrl, fixedUrl))
        {
            recoveries.Add(new ParseIssue
            {
                Line = 0,
                Kind = "malformed-url",
                Message = $"Fixed malformed URL '{originalUrl}' to '{fixedUrl}'.",
                Raw = raw
            });
        }

        var description = StripLeadingSeparator(rest);
        entry = new ParsedEntry
        {
            Name = name.Trim(),
            Url = fixedUrl,
            OriginalUrl = originalUrl.Trim(),
            Description = description,
            CategoryId = "",
            SourceLine = 0
        };
        return true;
    }

    internal static bool TryParseMarkdownLink(
        string content,
        out string name,
        out string url,
        out string rest,
        out List<ParseIssue> recoveries)
    {
        name = "";
        url = "";
        rest = "";
        recoveries = [];

        if (content.Length == 0 || content[0] != '[')
        {
            return false;
        }

        var depth = 0;
        var close = -1;
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == '[')
            {
                depth++;
            }
            else if (content[i] == ']')
            {
                depth--;
                if (depth == 0)
                {
                    close = i;
                    break;
                }
            }
        }

        if (close < 0)
        {
            return false;
        }

        name = content[1..close];
        if (name.Contains('[', StringComparison.Ordinal))
        {
            recoveries.Add(new ParseIssue
            {
                Line = 0,
                Kind = "nested-brackets",
                Message = $"Parsed entry name with nested brackets: '{name}'."
            });
        }

        var after = content[(close + 1)..];
        if (after.StartsWith('('))
        {
            var end = FindClosingParen(after);
            if (end < 0)
            {
                return false;
            }

            url = after[1..end];
            rest = after[(end + 1)..];
            return url.Length > 0;
        }

        if (after.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            var match = MissingOpenParen().Match(after);
            if (!match.Success)
            {
                return false;
            }

            url = match.Groups[1].Value;
            rest = match.Groups[2].Value;
            recoveries.Add(new ParseIssue
            {
                Line = 0,
                Kind = "malformed-link",
                Message = $"Recovered markdown link missing '(' for '{name}'."
            });
            return true;
        }

        return false;
    }

    private static int FindClosingParen(string afterOpen)
    {
        // afterOpen starts with '('
        var depth = 0;
        for (var i = 0; i < afterOpen.Length; i++)
        {
            if (afterOpen[i] == '(')
            {
                depth++;
            }
            else if (afterOpen[i] == ')')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static string StripLeadingSeparator(string rest)
    {
        var text = rest.Trim();
        if (text.StartsWith('-') || text.StartsWith('–') || text.StartsWith('—'))
        {
            text = text[1..].Trim();
        }
        else if (text.StartsWith(":-", StringComparison.Ordinal))
        {
            text = text[2..].Trim();
        }

        return text;
    }

    private static string CollapseWhitespace(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var ch in value.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace && builder.Length > 0)
            {
                builder.Append(' ');
            }

            pendingSpace = false;
            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string UniqueId(string baseId, HashSet<string> used)
    {
        var id = baseId;
        var n = 2;
        while (!used.Add(id))
        {
            id = $"{baseId}-{n++}";
        }

        return id;
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex BoldSegment();

    [GeneratedRegex(@"\[([^\[\]]+)\]\([^)]+\)|\[([^\[\]]+)\]")]
    private static partial Regex TagToken();

    [GeneratedRegex(@"^(https?://[^)\s]+)\)?(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex MissingOpenParen();
}
