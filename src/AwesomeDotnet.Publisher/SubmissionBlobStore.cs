using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace AwesomeDotnet.Publisher;

public interface IPublisherStore
{
    Task<IReadOnlyList<StoredSubmission>> ListAllAsync(CancellationToken cancellationToken);
    Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken);
}

public static class SubmissionBlobStore
{
    public static IPublisherStore Create(PublisherSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.StorageConnectionString))
        {
            return new BlobPublisherStore(settings.StorageConnectionString, settings.ContainerName);
        }

        if (!string.IsNullOrWhiteSpace(settings.LocalDirectory))
        {
            return new FilePublisherStore(settings.LocalDirectory);
        }

        throw new InvalidOperationException(
            "SUBMISSIONS_STORAGE_CONNECTION_STRING is required to publish approved submissions.");
    }
}

public sealed class BlobPublisherStore : IPublisherStore
{
    private readonly BlobContainerClient _container;

    public BlobPublisherStore(string connectionString, string containerName)
    {
        _container = new BlobContainerClient(connectionString, containerName);
    }

    public async Task<IReadOnlyList<StoredSubmission>> ListAllAsync(CancellationToken cancellationToken)
    {
        var results = new List<StoredSubmission>();
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "submissions/" }, cancellationToken))
        {
            if (!item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                item.Name.Count(ch => ch == '/') != 2)
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, SubmissionJsonContext.Default.SubmissionRecord);
            if (record is not null)
            {
                results.Add(new StoredSubmission
                {
                    Record = record,
                    ETag = response.Value.Details.ETag.ToString()
                });
            }
        }

        return results;
    }

    public async Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken)
    {
        var blob = _container.GetBlobClient(BlobName(record));
        var json = JsonSerializer.Serialize(record, SubmissionJsonContext.Default.SubmissionRecord);
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        };
        if (!string.IsNullOrWhiteSpace(etag))
        {
            options.Conditions = new BlobRequestConditions { IfMatch = new ETag(etag) };
        }

        await blob.UploadAsync(BinaryData.FromString(json), options, cancellationToken);

        var audit = _container.GetBlobClient(AuditBlobName(record));
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], SubmissionJsonContext.Default.ListAuditRecord);
        await audit.UploadAsync(
            BinaryData.FromString(auditJson),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" } },
            cancellationToken);
    }

    private static string BlobName(SubmissionRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return $"submissions/{year}/{record.Id}.json";
    }

    private static string AuditBlobName(SubmissionRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return $"audit/{year}/{record.Id}.json";
    }
}

public sealed class FilePublisherStore : IPublisherStore
{
    private readonly string _root;

    public FilePublisherStore(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public async Task<IReadOnlyList<StoredSubmission>> ListAllAsync(CancellationToken cancellationToken)
    {
        var submissionsRoot = Path.Combine(_root, "submissions");
        if (!Directory.Exists(submissionsRoot))
        {
            return [];
        }

        var results = new List<StoredSubmission>();
        foreach (var file in Directory.GetFiles(submissionsRoot, "*.json", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var record = JsonSerializer.Deserialize(json, SubmissionJsonContext.Default.SubmissionRecord);
            if (record is not null)
            {
                results.Add(new StoredSubmission { Record = record, ETag = "file" });
            }
        }

        return results;
    }

    public async Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        var path = Path.Combine(_root, "submissions", year, $"{record.Id}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(record, SubmissionJsonContext.Default.SubmissionRecord);
        await File.WriteAllTextAsync(path, json, cancellationToken);

        var auditPath = Path.Combine(_root, "audit", year, $"{record.Id}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(auditPath)!);
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], SubmissionJsonContext.Default.ListAuditRecord);
        await File.WriteAllTextAsync(auditPath, auditJson, cancellationToken);
    }
}
