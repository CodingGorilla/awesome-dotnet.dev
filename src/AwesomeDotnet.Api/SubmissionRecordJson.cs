using System.Text.Json;

namespace AwesomeDotnet.Api;

public static class SubmissionRecordJson
{
    public static SubmissionRecord? TryRead(string json)
    {
        try
        {
            var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.SubmissionRecord);
            return record is null ? null : Normalize(record);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static SubmissionRecord? TryRead(BinaryData content) =>
        TryRead(content.ToString());

    public static SubmissionRecord Normalize(SubmissionRecord? record)
    {
        record ??= new SubmissionRecord();
        record.Id ??= "";
        record.Kind = string.IsNullOrWhiteSpace(record.Kind) ? "new" : record.Kind;
        record.SubmitterId ??= "";
        record.SubmitterLogin ??= "";
        record.ProposedDescription ??= "";
        record.ProposedCategoryId ??= "";
        record.ProposedCategoryIds ??= [];
        record.Rationale ??= "";
        record.Tags ??= [];
        record.State = string.IsNullOrWhiteSpace(record.State) ? SubmissionStates.Received : record.State;
        record.RejectionReasons ??= [];
        record.Checks ??= [];
        record.CreatedAt ??= "";
        record.UpdatedAt ??= "";
        record.Audit ??= [];
        record.InjectionFlags ??= [];
        return record;
    }
}
