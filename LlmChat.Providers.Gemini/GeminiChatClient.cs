using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace LlmChat.Providers.Gemini;

/// <summary>
/// A <see cref="IChatClient"/> implementation backed by the Google Gemini
/// generateContent REST API. Maps Microsoft.Extensions.AI chat messages to
/// Gemini "contents" and exposes both buffered and streaming responses.
/// </summary>
public sealed class GeminiChatClient : IChatClient
{
    private readonly HttpClient _http;
    private readonly string _model;
    private readonly string? _systemPrompt;

    public GeminiChatClient(HttpClient http, string apiKey, string? model = null, string? systemPrompt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _http = http;
        _model = string.IsNullOrWhiteSpace(model) ? "gemini-2.0-flash" : model;
        _systemPrompt = systemPrompt;

        if (_http.BaseAddress is null)
            _http.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
        if (!_http.DefaultRequestHeaders.Contains("x-goog-api-key"))
            _http.DefaultRequestHeaders.Add("x-goog-api-key", apiKey);
    }

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _model;
        var payload = MapToPayload(messages);

        var result = await PostAsync(model, payload, cancellationToken).ConfigureAwait(false);

        var text = result.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text ?? string.Empty;
        var finish = result.Candidates?.FirstOrDefault()?.FinishReason;

        return new ChatResponse(new ChatMessage(ChatRole.Assistant, text))
        {
            ModelId = model,
            FinishReason = finish is null ? null : new ChatFinishReason(finish),
        };
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var model = options?.ModelId ?? _model;
        var endpoint = $"v1/models/{model}:streamGenerateContent?alt=sse";
        var payload = MapToPayload(messages);

        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = JsonContent.Create(payload, options: Json.Options)
        };
        req.Headers.Accept.ParseAdd("text/event-stream");

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                                    .ConfigureAwait(false);
        await EnsureSuccessAsync(resp, cancellationToken).ConfigureAwait(false);

        await using var stream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        string? line;
        while ((line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false)) is not null)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var json = line["data:".Length..].Trim();
            if (string.IsNullOrWhiteSpace(json) || json == "[DONE]") continue;

            var evt = JsonSerializer.Deserialize<GenerateContentResponse>(json, Json.Options);
            var chunk = evt?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
            if (!string.IsNullOrEmpty(chunk))
                yield return new ChatResponseUpdate(ChatRole.Assistant, chunk);
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType?.IsInstanceOfType(this) == true ? this : null;

    public void Dispose() { /* HttpClient lifetime owned by DI / caller */ }

    private async Task<GenerateContentResponse> PostAsync(string model, GenerateContentRequest payload, CancellationToken ct)
    {
        var endpoint = $"v1/models/{model}:generateContent";
        using var resp = await _http.PostAsJsonAsync(endpoint, payload, Json.Options, ct).ConfigureAwait(false);
        await EnsureSuccessAsync(resp, ct).ConfigureAwait(false);
        return await resp.Content.ReadFromJsonAsync<GenerateContentResponse>(Json.Options, ct).ConfigureAwait(false)
               ?? throw new InvalidOperationException("Empty Gemini response.");
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        if (resp.IsSuccessStatusCode) return;
        var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        throw new HttpRequestException($"Gemini API error {(int)resp.StatusCode} {resp.ReasonPhrase}: {body}");
    }

    private GenerateContentRequest MapToPayload(IEnumerable<ChatMessage> messages)
    {
        var contents = new List<Content>();
        var systemParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(_systemPrompt)) systemParts.Add(_systemPrompt!);

        foreach (var msg in messages)
        {
            var text = msg.Text;
            if (string.IsNullOrEmpty(text)) continue;

            if (msg.Role == ChatRole.System)
            {
                systemParts.Add(text);
                continue;
            }

            var role = msg.Role == ChatRole.Assistant ? "model" : "user";
            contents.Add(new Content(role, new[] { new Part(text) }));
        }

        SystemInstruction? sys = systemParts.Count > 0
            ? new SystemInstruction(new[] { new Part(string.Join("\n\n", systemParts)) })
            : null;

        return new GenerateContentRequest(contents, sys);
    }

    // === Gemini JSON DTOs ===
    private record Part([property: JsonPropertyName("text")] string Text);
    private record Content(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("parts")] IEnumerable<Part> Parts);
    private record SystemInstruction([property: JsonPropertyName("parts")] IEnumerable<Part> Parts);
    private record GenerateContentRequest(
        [property: JsonPropertyName("contents")] IEnumerable<Content> Contents,
        [property: JsonPropertyName("systemInstruction")] SystemInstruction? SystemInstruction);
    private record Candidate(
        [property: JsonPropertyName("content")] Content? Content,
        [property: JsonPropertyName("finishReason")] string? FinishReason);
    private record GenerateContentResponse(
        [property: JsonPropertyName("candidates")] IEnumerable<Candidate>? Candidates);

    private static class Json
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
    }
}
