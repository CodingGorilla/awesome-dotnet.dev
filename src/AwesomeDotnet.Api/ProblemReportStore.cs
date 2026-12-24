using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace AwesomeDotnet.Api;

public interface IProblemReportStore
{
    Task SaveAsync(ProblemReportRecord record, string? etag, CancellationToken cancellationToken);
    Task<StoredProblemReport?> GetAsync(string id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProblemReportRecord>> ListAllAsync(CancellationToken cancellationToken);
}

public interface ICatalogEditApiStore
{
    Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken);
    Task<StoredCatalogEdit?> GetByProjectIdAsync(string projectId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CatalogEditRecord>> ListAllAsync(CancellationToken cancellationToken);
}

public static class ProblemReportStoreFactory
{
    public static (IProblemReportStore Reports, ICatalogEditApiStore Edits) Create(SubmissionSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.StorageConnectionString))
        {
            return (
                new BlobProblemReportStore(settings.StorageConnectionString, settings.ContainerName),
                new BlobCatalogEditApiStore(settings.StorageConnectionString, settings.ContainerName));
        }

        if (settings.IsDevelopment || !string.IsNullOrWhiteSpace(settings.LocalDirectory))
        {
            var directory = string.IsNullOrWhiteSpace(settings.LocalDirectory)
                ? Path.Combine(".local", "submissions")
                : settings.LocalDirectory;
            return (new FileProblemReportStore(directory), new FileCatalogEditApiStore(directory));
        }

        throw new InvalidOperationException(
            "SUBMISSIONS_STORAGE_CONNECTION_STRING is required outside local development.");
    }
}

internal static class BlobContainerEnsure
{
    public static async Task EnsureAsync(
        BlobContainerClient container,
        bool allowCreate,
        CancellationToken cancellationToken)
    {
        if (await container.ExistsAsync(cancellationToken))
        {
            return;
        }

        if (allowCreate)
        {
            await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
            return;
        }

        throw new InvalidOperationException(
            $"Blob container '{container.Name}' was not found. Create the private container before using the submissions API.");
    }
}

public sealed class BlobProblemReportStore : IProblemReportStore
{
    private readonly BlobContainerClient _container;
    private readonly bool _allowCreateContainer;
    private readonly SemaphoreSlim _ensureGate = new(1, 1);
    private bool _ensured;

    public BlobProblemReportStore(string connectionString, string containerName)
    {
        _container = new BlobContainerClient(connectionString, containerName);
        _allowCreateContainer = connectionString.Equals("UseDevelopmentStorage=true", StringComparison.OrdinalIgnoreCase);
    }

    public async Task SaveAsync(ProblemReportRecord record, string? etag, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var blob = _container.GetBlobClient(BlobName(record));
        var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.ProblemReportRecord);
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        };
        options.Conditions = string.IsNullOrWhiteSpace(etag)
            ? new BlobRequestConditions { IfNoneMatch = ETag.All }
            : new BlobRequestConditions { IfMatch = new ETag(etag) };

        try
        {
            await blob.UploadAsync(BinaryData.FromString(json), options, cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status is 409 or 412)
        {
            throw new SubmissionConcurrencyException();
        }

        var audit = _container.GetBlobClient(AuditBlobName(record));
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], ApiJsonContext.Default.ListReportAuditRecord);
        await audit.UploadAsync(
            BinaryData.FromString(auditJson),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" } },
            cancellationToken);
    }

    public async Task<StoredProblemReport?> GetAsync(string id, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "reports/" }, cancellationToken))
        {
            if (!item.Name.EndsWith($"/{id}.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.ProblemReportRecord);
            return record is null
                ? null
                : new StoredProblemReport { Record = record, ETag = response.Value.Details.ETag.ToString() };
        }

        return null;
    }

    public async Task<IReadOnlyList<ProblemReportRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var results = new List<ProblemReportRecord>();
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "reports/" }, cancellationToken))
        {
            if (!item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                item.Name.Count(ch => ch == '/') != 2)
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.ProblemReportRecord);
            if (record is not null)
            {
                results.Add(record);
            }
        }

        return results;
    }

    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_ensured)
        {
            return;
        }

        await _ensureGate.WaitAsync(cancellationToken);
        try
        {
            if (_ensured)
            {
                return;
            }

            await BlobContainerEnsure.EnsureAsync(_container, _allowCreateContainer, cancellationToken);
            _ensured = true;
        }
        finally
        {
            _ensureGate.Release();
        }
    }

    private static string BlobName(ProblemReportRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return $"reports/{year}/{record.Id}.json";
    }

    private static string AuditBlobName(ProblemReportRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return $"report-audit/{year}/{record.Id}.json";
    }
}

public sealed class BlobCatalogEditApiStore : ICatalogEditApiStore
{
    private readonly BlobContainerClient _container;
    private readonly bool _allowCreateContainer;
    private readonly SemaphoreSlim _ensureGate = new(1, 1);
    private bool _ensured;

    public BlobCatalogEditApiStore(string connectionString, string containerName)
    {
        _container = new BlobContainerClient(connectionString, containerName);
        _allowCreateContainer = connectionString.Equals("UseDevelopmentStorage=true", StringComparison.OrdinalIgnoreCase);
    }

    public async Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var blob = _container.GetBlobClient(BlobName(record.ProjectId));
        var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.CatalogEditRecord);
        var options = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        };
        if (string.IsNullOrWhiteSpace(etag))
        {
            options.Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All };
        }
        else
        {
            options.Conditions = new BlobRequestConditions { IfMatch = new ETag(etag) };
        }

        try
        {
            await blob.UploadAsync(BinaryData.FromString(json), options, cancellationToken);
        }
        catch (RequestFailedException ex) when (ex.Status is 409 or 412)
        {
            throw new SubmissionConcurrencyException();
        }

        var audit = _container.GetBlobClient(AuditBlobName(record.ProjectId));
        var auditJson = JsonSerializer.Serialize(record.Audit ?? [], ApiJsonContext.Default.ListCatalogEditAuditRecord);
        await audit.UploadAsync(
            BinaryData.FromString(auditJson),
            new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" } },
            cancellationToken);
    }

    public async Task<StoredCatalogEdit?> GetByProjectIdAsync(string projectId, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var blob = _container.GetBlobClient(BlobName(projectId));
        if (!await blob.ExistsAsync(cancellationToken))
        {
            return null;
        }

        var response = await blob.DownloadContentAsync(cancellationToken);
        var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.CatalogEditRecord);
        return record is null
            ? null
            : new StoredCatalogEdit { Record = record, ETag = response.Value.Details.ETag.ToString() };
    }

    public async Task<IReadOnlyList<CatalogEditRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var results = new List<CatalogEditRecord>();
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "catalog-edits/" }, cancellationToken))
        {
            if (!item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                item.Name.Count(ch => ch == '/') != 1)
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.CatalogEditRecord);
            if (record is not null)
            {
                results.Add(record);
            }
        }

        return results;
    }

    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_ensured)
        {
            return;
        }

        await _ensureGate.WaitAsync(cancellationToken);
        try
        {
            if (_ensured)
            {
                return;
            }

            await BlobContainerEnsure.EnsureAsync(_container, _allowCreateContainer, cancellationToken);
            _ensured = true;
        }
        finally
        {
            _ensureGate.Release();
        }
    }

    private static string BlobName(string projectId) => $"catalog-edits/{projectId}.json";

    private static string AuditBlobName(string projectId) => $"catalog-edit-audit/{projectId}.json";
}

public sealed class FileProblemReportStore : IProblemReportStore
{
    private readonly string _root;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileProblemReportStore(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task SaveAsync(ProblemReportRecord record, string? etag, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = PathFor(record);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (etag is null && File.Exists(path))
            {
                throw new IOException("Report already exists.");
            }

            var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.ProblemReportRecord);
            await File.WriteAllTextAsync(path, json, cancellationToken);

            var auditPath = AuditPathFor(record);
            Directory.CreateDirectory(Path.GetDirectoryName(auditPath)!);
            var auditJson = JsonSerializer.Serialize(record.Audit ?? [], ApiJsonContext.Default.ListReportAuditRecord);
            await File.WriteAllTextAsync(auditPath, auditJson, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<StoredProblemReport?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var reportsRoot = Path.Combine(_root, "reports");
        var match = Directory.Exists(reportsRoot)
            ? Directory.GetFiles(reportsRoot, $"{id}.json", SearchOption.AllDirectories).FirstOrDefault()
            : null;
        if (match is null)
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(match, cancellationToken);
        var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.ProblemReportRecord);
        return record is null ? null : new StoredProblemReport { Record = record, ETag = "file" };
    }

    public async Task<IReadOnlyList<ProblemReportRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        var reportsRoot = Path.Combine(_root, "reports");
        if (!Directory.Exists(reportsRoot))
        {
            return [];
        }

        var results = new List<ProblemReportRecord>();
        foreach (var file in Directory.GetFiles(reportsRoot, "*.json", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.ProblemReportRecord);
            if (record is not null)
            {
                results.Add(record);
            }
        }

        return results;
    }

    private string PathFor(ProblemReportRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return Path.Combine(_root, "reports", year, $"{record.Id}.json");
    }

    private string AuditPathFor(ProblemReportRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return Path.Combine(_root, "report-audit", year, $"{record.Id}.json");
    }
}

public sealed class FileCatalogEditApiStore : ICatalogEditApiStore
{
    private readonly string _root;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileCatalogEditApiStore(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task SaveAsync(CatalogEditRecord record, string? etag, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = Path.Combine(_root, "catalog-edits", $"{record.ProjectId}.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (etag is null && File.Exists(path))
            {
                var existingJson = await File.ReadAllTextAsync(path, cancellationToken);
                var existing = JsonSerializer.Deserialize(existingJson, ApiJsonContext.Default.CatalogEditRecord);
                if (existing is not null &&
                    string.Equals(existing.Status, CatalogEditStatuses.Pending, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("A pending catalog edit already exists.");
                }
            }

            var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.CatalogEditRecord);
            await File.WriteAllTextAsync(path, json, cancellationToken);

            var auditPath = Path.Combine(_root, "catalog-edit-audit", $"{record.ProjectId}.json");
            Directory.CreateDirectory(Path.GetDirectoryName(auditPath)!);
            var auditJson = JsonSerializer.Serialize(record.Audit ?? [], ApiJsonContext.Default.ListCatalogEditAuditRecord);
            await File.WriteAllTextAsync(auditPath, auditJson, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<StoredCatalogEdit?> GetByProjectIdAsync(string projectId, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_root, "catalog-edits", $"{projectId}.json");
        if (!File.Exists(path))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, cancellationToken);
        var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.CatalogEditRecord);
        return record is null ? null : new StoredCatalogEdit { Record = record, ETag = "file" };
    }

    public async Task<IReadOnlyList<CatalogEditRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        var editsRoot = Path.Combine(_root, "catalog-edits");
        if (!Directory.Exists(editsRoot))
        {
            return [];
        }

        var results = new List<CatalogEditRecord>();
        foreach (var file in Directory.GetFiles(editsRoot, "*.json", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.CatalogEditRecord);
            if (record is not null)
            {
                results.Add(record);
            }
        }

        return results;
    }
}
