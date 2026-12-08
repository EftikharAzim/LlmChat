using LlmChat.Core;
using LlmChat.Providers.Gemini;
using LlmChat.Rag;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LlmChat.Evals;

/// <summary>
/// Builds a real Gemini-backed RAG stack over a throwaway SQLite db and ingests
/// the eval corpus once. Disabled (Enabled == false) when no GEMINI_API_KEY is
/// present, so `dotnet test` stays green in CI without a key.
/// </summary>
public sealed class RagEvalFixture : IAsyncLifetime
{
    public bool Enabled { get; private set; }
    public IServiceProvider Services { get; private set; } = default!;

    public IRagService Rag => Services.GetRequiredService<IRagService>();
    public IVectorStore Store => Services.GetRequiredService<IVectorStore>();
    public IEmbeddingGenerator<string, Embedding<float>> Embeddings =>
        Services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
    public IChatClient Chat => Services.GetRequiredService<IChatClient>();

    private string _dbPath = "";

    public async Task InitializeAsync()
    {
        var apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Enabled = false;
            return;
        }

        _dbPath = Path.Combine(Path.GetTempPath(), $"llmchat-eval-{Guid.NewGuid():N}.db");

        var services = new ServiceCollection();
        services.AddGemini(new GeminiOptions { ApiKey = apiKey });
        services.AddRag(new RagOptions { DbPath = _dbPath });
        Services = services.BuildServiceProvider();

        var ingestor = Services.GetRequiredService<IDocumentIngestor>();
        foreach (var (source, text) in EvalData.Corpus)
            await ingestor.IngestTextAsync(source, text);

        Enabled = true;
    }

    public Task DisposeAsync()
    {
        try { if (File.Exists(_dbPath)) File.Delete(_dbPath); } catch { /* best effort */ }
        return Task.CompletedTask;
    }
}

[CollectionDefinition("rag")]
public sealed class RagCollection : ICollectionFixture<RagEvalFixture> { }
