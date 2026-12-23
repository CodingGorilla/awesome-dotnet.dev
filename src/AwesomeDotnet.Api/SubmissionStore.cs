using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace AwesomeDotnet.Api;

public interface ISubmissionStore
{
    Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken);
    Task<StoredSubmission?> GetAsync(string id, CancellationToken cancellationToken);
    Task<IReadOnlyList<SubmissionRecord>> ListAllAsync(CancellationToken cancellationToken);
}

public static class SubmissionStoreFactory
{
    public static ISubmissionStore Create(SubmissionSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.StorageConnectionString) &&
            !settings.StorageConnectionString.Equals("UseDevelopmentStorage=true", StringComparison.OrdinalIgnoreCase))
        {
            return new BlobSubmissionStore(settings.StorageConnectionString, settings.ContainerName);
        }

        if (!string.IsNullOrWhiteSpace(settings.StorageConnectionString) &&
            settings.StorageConnectionString.Equals("UseDevelopmentStorage=true", StringComparison.OrdinalIgnoreCase))
        {
            return new BlobSubmissionStore(settings.StorageConnectionString, settings.ContainerName);
        }

        if (settings.IsDevelopment || !string.IsNullOrWhiteSpace(settings.LocalDirectory))
        {
            var directory = string.IsNullOrWhiteSpace(settings.LocalDirectory)
                ? Path.Combine(".local", "submissions")
                : settings.LocalDirectory;
            return new FileSubmissionStore(directory);
        }

        throw new InvalidOperationException(
            "SUBMISSIONS_STORAGE_CONNECTION_STRING is required outside local development.");
    }
}

public sealed class BlobSubmissionStore : ISubmissionStore
{
    private readonly BlobContainerClient _container;
    private readonly bool _allowCreateContainer;
    private readonly SemaphoreSlim _ensureGate = new(1, 1);
    private bool _ensured;

    public BlobSubmissionStore(string connectionString, string containerName)
    {
        _container = new BlobContainerClient(connectionString, containerName);
        _allowCreateContainer = connectionString.Equals("UseDevelopmentStorage=true", StringComparison.OrdinalIgnoreCase);
    }

    public async Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var blob = _container.GetBlobClient(BlobName(record));
        var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.SubmissionRecord);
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

        await blob.UploadAsync(BinaryData.FromString(json), options, cancellationToken);
    }

    public async Task<StoredSubmission?> GetAsync(string id, CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "submissions/" }, cancellationToken))
        {
            if (!item.Name.EndsWith($"/{id}.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.SubmissionRecord);
            if (record is null)
            {
                return null;
            }

            return new StoredSubmission
            {
                Record = record,
                ETag = response.Value.Details.ETag.ToString()
            };
        }

        return null;
    }

    public async Task<IReadOnlyList<SubmissionRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        await EnsureContainerAsync(cancellationToken);
        var results = new List<SubmissionRecord>();
        await foreach (var item in _container.GetBlobsAsync(new GetBlobsOptions { Prefix = "submissions/" }, cancellationToken))
        {
            if (!item.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                item.Name.Count(ch => ch == '/') != 2)
            {
                continue;
            }

            var blob = _container.GetBlobClient(item.Name);
            var response = await blob.DownloadContentAsync(cancellationToken);
            var record = JsonSerializer.Deserialize(response.Value.Content, ApiJsonContext.Default.SubmissionRecord);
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

            if (!await _container.ExistsAsync(cancellationToken))
            {
                if (_allowCreateContainer)
                {
                    await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Blob container '{_container.Name}' was not found. Create the private container before using the submissions API.");
                }
            }

            _ensured = true;
        }
        finally
        {
            _ensureGate.Release();
        }
    }

    private static string BlobName(SubmissionRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return $"submissions/{year}/{record.Id}.json";
    }
}

public sealed class FileSubmissionStore : ISubmissionStore
{
    private readonly string _root;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public FileSubmissionStore(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
    }

    public async Task SaveAsync(SubmissionRecord record, string? etag, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var path = PathFor(record);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (etag is null && File.Exists(path))
            {
                throw new IOException("Submission already exists.");
            }

            var json = JsonSerializer.Serialize(record, ApiJsonContext.Default.SubmissionRecord);
            await File.WriteAllTextAsync(path, json, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<StoredSubmission?> GetAsync(string id, CancellationToken cancellationToken)
    {
        var match = Directory.Exists(_root)
            ? Directory.GetFiles(_root, $"{id}.json", SearchOption.AllDirectories).FirstOrDefault()
            : null;
        if (match is null)
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(match, cancellationToken);
        var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.SubmissionRecord);
        return record is null ? null : new StoredSubmission { Record = record, ETag = "file" };
    }

    public async Task<IReadOnlyList<SubmissionRecord>> ListAllAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_root))
        {
            return [];
        }

        var results = new List<SubmissionRecord>();
        foreach (var file in Directory.GetFiles(_root, "*.json", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var json = await File.ReadAllTextAsync(file, cancellationToken);
            var record = JsonSerializer.Deserialize(json, ApiJsonContext.Default.SubmissionRecord);
            if (record is not null)
            {
                results.Add(record);
            }
        }

        return results;
    }

    private string PathFor(SubmissionRecord record)
    {
        var year = record.CreatedAt.Length >= 4 ? record.CreatedAt[..4] : DateTime.UtcNow.Year.ToString();
        return Path.Combine(_root, "submissions", year, $"{record.Id}.json");
    }
}
