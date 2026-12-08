using LlmChat.Core;
using Microsoft.Extensions.DependencyInjection;

namespace LlmChat.Rag;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the RAG pipeline (chunker, SQLite vector store, ingestor, service).
    /// Assumes an <see cref="Microsoft.Extensions.AI.IChatClient"/> and an
    /// embedding generator are already registered (e.g. via AddGemini).
    /// </summary>
    public static IServiceCollection AddRag(this IServiceCollection services, RagOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<IChunker>(new RecursiveTextChunker(options));
        services.AddSingleton<IVectorStore>(new SqliteVectorStore(options));
        services.AddSingleton<IDocumentIngestor, DocumentIngestor>();
        services.AddSingleton<IRagService, RagService>();
        return services;
    }
}
