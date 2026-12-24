using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace AwesomeDotnet.Core;

public interface ICatalogEditStore
{
    Task<IReadOnlyList<StoredCatalogEdit>> ListAllAsync(CancellationToken cancellationToken);
    Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken);
}

public static class CatalogEditBlobStore
{
    public static ICatalogEditStore Create(PublisherSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.StorageConnectionString))
        {
            return new BlobCatalogEditStore(settings.StorageConnectionString, settings.ContainerName);
        }

        if (!string.IsNullOrWhiteSpace(settings.LocalDirectory))
        {
            return new FileCatalogEditStore(settings.LocalDirectory);
        }

        throw new InvalidOperationException(
            "SUBMISSIONS_STORAGE_CONNECTION_STRING is required to publish catalog edits.");
    }
}

public sealed class BlobCatalogEditStore : ICatalogEditStore
{
    private readonly BlobContainerClient _container;

    public BlobCatalogEditStore(string connectionString, string containerName)
    {
        _container = new BlobContainerClient(connectionString, containerName);
    }

    public async Task<IReadOnlyList<StoredCatalogEdit>> ListAllAsync(CancellationToken cancellationToken)
    {
        var results = new List<StoredCatalogEdit>();
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "catalog-edits/" }, cancellationToken))
        {
            if (!item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                item.Name.Count(ch => ch == '/') != 1)
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, CatalogEditJsonContext.Default.CatalogEditRecord);
            if (record is not null)
            {
                results.Add(new StoredCatalogEdit
                {
                    Record = record,
                    ETag = response.Value.Details.ETag.ToString()
                });
            }
        }

        return results;
    }

    public async Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken)
    {
        var blob = _container.GetBlobClient(BlobName(record));
        var json = JsonSerializer.Serialize(record, CatalogEditJsonContext.Default.CatalogEditRecord);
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
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], CatalogEditJsonContext.Default.ListCatalogEditAuditRecord);
        await audit.UploadAsync(
            BinaryData.FromString(auditJson),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" } },
            cancellationToken);
    }

    private static string BlobName(CatalogEditRecord record) => $"catalog-edits/{record.ProjectId}.json";

    private static string AuditBlobName(CatalogEditRecord record) => $"catalog-edit-audit/{record.ProjectId}.json";
}

public sealed class FileCatalogEditStore : ICatalogEditStore
{
    private readonly string _root;

    public FileCatalogEditStore(string root)
    {
        _root = Path.GetFullPath(root);
    }

    public async Task<IReadOnlyList<StoredCatalogEdit>> ListAllAsync(CancellationToken cancellationToken)
    {
        var editsRoot = Path.Combine(_root, "catalog-edits");
        if (!Directory.Exists(editsRoot))
        {
            return [];
        }

        var results = new List<StoredCatalogEdit>();
        foreach (var file in Directory.GetFiles(editsRoot, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var record = JsonSerializer.Deserialize(json, CatalogEditJsonContext.Default.CatalogEditRecord);
            if (record is not null)
            {
                results.Add(new StoredCatalogEdit { Record = record, ETag = "file" });
            }
        }

        return results;
    }

    public async Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_root, "catalog-edits", $"{record.ProjectId}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(record, CatalogEditJsonContext.Default.CatalogEditRecord);
        await File.WriteAllTextAsync(path, json, cancellationToken);

        var auditPath = Path.Combine(_root, "catalog-edit-audit", $"{record.ProjectId}.json");
        Directory.CreateDirectory(Path.GetDirectoryName(auditPath)!);
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], CatalogEditJsonContext.Default.ListCatalogEditAuditRecord);
        await File.WriteAllTextAsync(auditPath, auditJson, cancellationToken);
    }
}
