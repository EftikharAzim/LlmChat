using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;

namespace LlmChat.Providers.Gemini;

/// <summary>
/// An <see cref="IEmbeddingGenerator{String, Embedding}"/> backed by the Gemini
/// batchEmbedContents REST API (default model text-embedding-004, 768 dims).
/// </summary>
public sealed class GeminiEmbeddingGenerator : IEmbeddingGenerator<string, Embedding<float>>
{
    private readonly HttpClient _http;
    private readonly string _model;

    public GeminiEmbeddingGenerator(HttpClient http, string apiKey, string? model = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _http = http;
        _model = string.IsNullOrWhiteSpace(model) ? "text-embedding-004" : model;

        if (_http.BaseAddress is null)
            _http.BaseAddress = new Uri("https://generativelanguage.googleapis.com/");
        if (!_http.DefaultRequestHeaders.Contains("x-goog-api-key"))
            _http.DefaultRequestHeaders.Add("x-goog-api-key", apiKey);
    }

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values,
        EmbeddingGenerationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var inputs = values.ToList();
        var modelPath = $"models/{_model}";
        var request = new BatchRequest(
            inputs.Select(t => new EmbedRequest(modelPath, new Content(new[] { new Part(t) }))).ToList());

        var endpoint = $"v1/models/{_model}:batchEmbedContents";
        using var resp = await _http.PostAsJsonAsync(endpoint, request, cancellationToken).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new HttpRequestException($"Gemini embeddings error {(int)resp.StatusCode} {resp.ReasonPhrase}: {body}");
        }

        var parsed = await resp.Content.ReadFromJsonAsync<BatchResponse>(cancellationToken).ConfigureAwait(false)
                     ?? throw new InvalidOperationException("Empty Gemini embeddings response.");

        var result = new GeneratedEmbeddings<Embedding<float>>();
        foreach (var e in parsed.Embeddings ?? Enumerable.Empty<EmbeddingValues>())
            result.Add(new Embedding<float>((e.Values ?? Array.Empty<float>()).ToArray()));

        return result;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType?.IsInstanceOfType(this) == true ? this : null;

    public void Dispose() { /* HttpClient lifetime owned by DI / caller */ }

    private record Part([property: JsonPropertyName("text")] string Text);
    private record Content([property: JsonPropertyName("parts")] IEnumerable<Part> Parts);
    private record EmbedRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("content")] Content Content);
    private record BatchRequest([property: JsonPropertyName("requests")] IEnumerable<EmbedRequest> Requests);
    private record EmbeddingValues([property: JsonPropertyName("values")] float[]? Values);
    private record BatchResponse([property: JsonPropertyName("embeddings")] IEnumerable<EmbeddingValues>? Embeddings);
}
