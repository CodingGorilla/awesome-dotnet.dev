namespace AwesomeDotnet.Api.Tests;

public sealed class SubmissionRecordJsonTests
{
    [Fact]
    public void TryRead_fills_defaults_when_required_fields_are_missing()
    {
        const string json = """
            {
              "id": "2a880a1d1fbe4573a11169b1fcacbca3",
              "submitterLogin": "octocat",
              "proposedDescription": "A scanner.",
              "proposedCategoryId": "testing",
              "state": "approved",
              "createdAt": "2026-02-01T00:00:00Z",
              "updatedAt": "2026-02-02T00:00:00Z",
              "catalogPublishStatus": "published"
            }
            """;

        var record = SubmissionRecordJson.TryRead(json);

        Assert.NotNull(record);
        Assert.Equal("2a880a1d1fbe4573a11169b1fcacbca3", record.Id);
        Assert.Equal("", record.SubmitterId);
        Assert.Equal("", record.Rationale);
        Assert.Equal("approved", record.State);
        Assert.Equal("published", record.CatalogPublishStatus);
    }

    [Fact]
    public void TryRead_returns_null_for_unreadable_json()
    {
        Assert.Null(SubmissionRecordJson.TryRead("{not json"));
    }
}
