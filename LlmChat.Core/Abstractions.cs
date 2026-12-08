namespace LlmChat.Core;

/// <summary>Splits raw document text into overlapping chunks suitable for embedding.</summary>
public interface IChunker
{
    IReadOnlyList<string> Chunk(string text);
}

/// <summary>Persists embedded chunks and answers nearest-neighbour queries.</summary>
public interface IVectorStore
{
    Task InitializeAsync(CancellationToken ct = default);
    Task UpsertAsync(IEnumerable<EmbeddedChunk> chunks, CancellationToken ct = default);
    Task<IReadOnlyList<ScoredChunk>> SearchAsync(ReadOnlyMemory<float> queryEmbedding, int topK, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
}

/// <summary>Loads source content, chunks it, embeds it, and stores it.</summary>
public interface IDocumentIngestor
{
    Task<int> IngestTextAsync(string source, string text, CancellationToken ct = default);
    Task<int> IngestFileAsync(string path, CancellationToken ct = default);
    Task<int> IngestDirectoryAsync(string directory, string searchPattern = "*.*", CancellationToken ct = default);
}

/// <summary>Retrieves relevant chunks and produces a grounded, cited answer.</summary>
public interface IRagService
{
    Task<RagAnswer> AskAsync(string question, int topK = 5, CancellationToken ct = default);
    IAsyncEnumerable<string> AskStreamingAsync(string question, int topK = 5, CancellationToken ct = default);
}
