namespace AwesomeDotnet.Api;

public static class AuditTrail
{
    public static void Record(
        SubmissionRecord record,
        string who,
        string? fromState,
        string toState,
        string reason,
        string? when = null)
    {
        var stamp = when ?? DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        record.Audit ??= [];
        record.Audit.Add(new AuditRecord
        {
            Who = who,
            When = stamp,
            FromState = fromState,
            ToState = toState,
            Reason = reason
        });
    }

    public static void RecordIfChanged(
        SubmissionRecord record,
        string who,
        string fromState,
        string reason,
        string? when = null)
    {
        if (string.Equals(fromState, record.State, StringComparison.Ordinal))
        {
            return;
        }

        Record(record, who, fromState, record.State, reason, when ?? record.UpdatedAt);
    }
}

public static class InjectionScanner
{
    private static readonly string[] Markers =
    [
        "ignore previous instructions",
        "ignore the listing standards",
        "disregard previous",
        "system prompt",
        "you are now",
        "override the rules"
    ];

    public static List<string> Scan(SubmissionRecord record)
    {
        var flags = new List<string>();
        ScanField(flags, "title", record.ProposedTitle);
        ScanField(flags, "description", record.ProposedDescription);
        ScanField(flags, "rationale", record.Rationale);
        ScanField(flags, "readme", record.ReviewFacts?.ReadmeExcerpt);
        ScanField(flags, "appeal", record.Appeal?.Text);
        return flags;
    }

    private static void ScanField(List<string> flags, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        foreach (var marker in Markers)
        {
            if (value.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                flags.Add($"Possible instruction-like text in {field}: \"{marker}\".");
            }
        }
    }
}
