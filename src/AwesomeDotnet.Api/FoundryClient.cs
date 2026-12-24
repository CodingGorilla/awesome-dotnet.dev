using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;

namespace AwesomeDotnet.Api;

public sealed class FoundryClient
{
    private static readonly TokenRequestContext TokenRequest = new(["https://ai.azure.com/.default"]);
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SubmissionSettings _settings;
    private readonly TokenCredential? _credential;

    public FoundryClient(IHttpClientFactory httpClientFactory, SubmissionSettings settings)
    {
        _httpClientFactory = httpClientFactory;
        _settings = settings;
        _credential = settings.FoundryUseManagedIdentity ? new DefaultAzureCredential() : null;
    }

    public async Task<FoundryCallResult> CompleteJsonAsync(
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        FoundryCallResult? last = null;
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            last = await SendOnceAsync(systemPrompt, userPrompt, cancellationToken);
            last.AttemptCount = attempt;
            if (!last.Transient || attempt == 2)
            {
                return last;
            }
        }

        return last ?? FoundryCallResult.Fail("The model call did not run.", transient: false, attempts: 0);
    }

    private async Task<FoundryCallResult> SendOnceAsync(
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient("foundry");
        using var request = new HttpRequestMessage(HttpMethod.Post, CompletionsUrl(_settings.FoundryEndpoint!));
        request.Headers.Accept.ParseAdd("application/json");

        try
        {
            if (_settings.FoundryUseManagedIdentity)
            {
                var token = await _credential!.GetTokenAsync(TokenRequest, cancellationToken);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            }
            else
            {
                request.Headers.TryAddWithoutValidation("api-key", _settings.FoundryApiKey);
            }
        }
        catch (Exception ex) when (ex is AuthenticationFailedException or CredentialUnavailableException)
        {
            return FoundryCallResult.Fail("Could not acquire a Foundry access token: " + ex.Message, transient: false, attempts: 1);
        }

        var payload = BuildPayload(systemPrompt, userPrompt);
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return FoundryCallResult.Fail("The Foundry request timed out.", transient: true, attempts: 1);
        }
        catch (HttpRequestException ex)
        {
            return FoundryCallResult.Fail("The Foundry request failed: " + ex.Message, transient: true, attempts: 1);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
                (int)response.StatusCode >= 500)
            {
                return FoundryCallResult.Fail(
                    $"Foundry returned HTTP {(int)response.StatusCode}.",
                    transient: true,
                    attempts: 1);
            }

            if (!response.IsSuccessStatusCode)
            {
                return FoundryCallResult.Fail(
                    $"Foundry returned HTTP {(int)response.StatusCode}.",
                    transient: false,
                    attempts: 1);
            }

            var content = ReadMessageContent(body);
            if (string.IsNullOrWhiteSpace(content))
            {
                return FoundryCallResult.Fail("Foundry returned an empty completion.", transient: false, attempts: 1);
            }

            return FoundryCallResult.Ok(content);
        }
    }

    private string BuildPayload(string systemPrompt, string userPrompt)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("model", _settings.FoundryDeploymentName);
            writer.WriteNumber("max_completion_tokens", 1200);
            writer.WriteString("reasoning_effort", "low");
            writer.WriteStartArray("messages");
            writer.WriteStartObject();
            writer.WriteString("role", "system");
            writer.WriteString("content", systemPrompt);
            writer.WriteEndObject();
            writer.WriteStartObject();
            writer.WriteString("role", "user");
            writer.WriteString("content", userPrompt);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WritePropertyName("response_format");
            writer.WriteStartObject();
            writer.WriteString("type", "json_schema");
            writer.WritePropertyName("json_schema");
            writer.WriteStartObject();
            writer.WriteString("name", "submission_review");
            writer.WriteBoolean("strict", true);
            writer.WritePropertyName("schema");
            WriteSchema(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteSchema(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteStartArray("required");
        writer.WriteStringValue("generallyUseful");
        writer.WriteStringValue("documentationQuality");
        writer.WriteStringValue("overallRecommendation");
        writer.WriteStringValue("overallReason");
        writer.WriteEndArray();
        writer.WritePropertyName("properties");
        writer.WriteStartObject();
        WriteCriterion(writer, "generallyUseful");
        WriteCriterion(writer, "documentationQuality");
        writer.WritePropertyName("overallRecommendation");
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WriteStartArray("enum");
        writer.WriteStringValue("accept");
        writer.WriteStringValue("reject");
        writer.WriteStringValue("needs_human");
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WritePropertyName("overallReason");
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteCriterion(Utf8JsonWriter writer, string name)
    {
        writer.WritePropertyName(name);
        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteStartArray("required");
        writer.WriteStringValue("opinion");
        writer.WriteStringValue("reason");
        writer.WriteEndArray();
        writer.WritePropertyName("properties");
        writer.WriteStartObject();
        writer.WritePropertyName("opinion");
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WriteStartArray("enum");
        writer.WriteStringValue("pass");
        writer.WriteStringValue("fail");
        writer.WriteStringValue("unclear");
        writer.WriteEndArray();
        writer.WriteEndObject();
        writer.WritePropertyName("reason");
        writer.WriteStartObject();
        writer.WriteString("type", "string");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static string? ReadMessageContent(string body)
    {
        using var doc = JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) ||
            choices.ValueKind != JsonValueKind.Array ||
            choices.GetArrayLength() == 0)
        {
            return null;
        }

        var message = choices[0].GetProperty("message");
        if (message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String)
        {
            return content.GetString();
        }

        return null;
    }

    internal static string CompletionsUrl(string endpoint)
    {
        var trimmed = endpoint.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (trimmed.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed + "/chat/completions";
        }

        return trimmed + "/openai/v1/chat/completions";
    }
}

public sealed class FoundryCallResult
{
    public bool Succeeded { get; init; }
    public bool Transient { get; init; }
    public string? Content { get; init; }
    public string? Error { get; init; }
    public int AttemptCount { get; set; }

    public static FoundryCallResult Ok(string content) => new()
    {
        Succeeded = true,
        Content = content
    };

    public static FoundryCallResult Fail(string error, bool transient, int attempts) => new()
    {
        Succeeded = false,
        Transient = transient,
        Error = error,
        AttemptCount = attempts
    };
}
