using System.Net;
using System.Net.Http.Headers;

namespace AwesomeDotnet.CatalogChecks;

public sealed class HttpFetcher : IDisposable
{
    public const string UserAgent = "awesome-dotnet.dev-catalog-checks/1.0 (+https://github.com/CodingGorilla/awesome-dotnet.dev)";

    private readonly HttpClient _client;
    private readonly int _delayMs;
    private readonly Dictionary<string, DateTimeOffset> _lastRequestByHost = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, FetchResult> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public HttpFetcher(int delayMs)
    {
        _delayMs = Math.Max(0, delayMs);
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All,
            MaxAutomaticRedirections = 8
        };
        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(40)
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
    }

    public HttpClient Client => _client;

    public async Task<FetchResult> GetAsync(string url, CancellationToken cancellationToken, bool useCache = true)
    {
        var key = "GET " + url;
        if (useCache && _cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var result = await SendAsync(HttpMethod.Get, url, body: null, headers: null, cancellationToken);
        if (useCache)
        {
            _cache[key] = result;
        }

        return result;
    }

    public async Task<FetchResult> HeadOrGetAsync(string url, CancellationToken cancellationToken)
    {
        var head = await SendAsync(HttpMethod.Head, url, body: null, headers: null, cancellationToken);
        if (head.StatusCode is >= 200 and < 400)
        {
            return head;
        }

        return await GetAsync(url, cancellationToken);
    }

    public async Task<FetchResult> SendAsync(
        HttpMethod method,
        string url,
        HttpContent? body,
        IReadOnlyDictionary<string, string>? headers,
        CancellationToken cancellationToken)
    {
        await DelayForHostAsync(url, cancellationToken);

        byte[]? bodyBytes = null;
        string? bodyMediaType = null;
        if (body is not null)
        {
            bodyBytes = await body.ReadAsByteArrayAsync(cancellationToken);
            bodyMediaType = body.Headers.ContentType?.ToString();
        }

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(method, url);
                if (bodyBytes is not null)
                {
                    request.Content = new ByteArrayContent(bodyBytes);
                    if (!string.IsNullOrEmpty(bodyMediaType))
                    {
                        request.Content.Headers.TryAddWithoutValidation("Content-Type", bodyMediaType);
                    }
                }

                if (headers is not null)
                {
                    foreach (var (name, value) in headers)
                    {
                        request.Headers.TryAddWithoutValidation(name, value);
                    }
                }

                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
                var content = response.Content is null
                    ? ""
                    : await response.Content.ReadAsStringAsync(cancellationToken);

                if ((int)response.StatusCode == 429 || (int)response.StatusCode >= 500)
                {
                    if (attempt < 4)
                    {
                        var retryAfter = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                        await Task.Delay(retryAfter, cancellationToken);
                        continue;
                    }
                }

                return new FetchResult(
                    (int)response.StatusCode,
                    response.RequestMessage?.RequestUri?.ToString() ?? url,
                    content,
                    response.IsSuccessStatusCode,
                    null);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                if (attempt == 4)
                {
                    return new FetchResult(null, url, "", false, ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), cancellationToken);
            }
        }

        return new FetchResult(null, url, "", false, "Request failed.");
    }

    private async Task DelayForHostAsync(string url, CancellationToken cancellationToken)
    {
        if (_delayMs <= 0 || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return;
        }

        var host = uri.Host;
        if (host.Equals("api.github.com", StringComparison.OrdinalIgnoreCase) ||
            host.Equals("raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_lastRequestByHost.TryGetValue(host, out var last))
            {
                var wait = last.AddMilliseconds(_delayMs) - DateTimeOffset.UtcNow;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken);
                }
            }

            _lastRequestByHost[host] = DateTimeOffset.UtcNow;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _gate.Dispose();
    }
}

public sealed record FetchResult(
    int? StatusCode,
    string FinalUrl,
    string Body,
    bool Success,
    string? Error);
