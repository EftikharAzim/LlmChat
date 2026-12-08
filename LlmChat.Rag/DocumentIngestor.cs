using System.Security.Cryptography;
using System.Text;
using LlmChat.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace LlmChat.Rag;

public sealed class DocumentIngestor : IDocumentIngestor
{
    private static readonly string[] DefaultExtensions =
        { ".txt", ".md", ".markdown", ".cs", ".json", ".yml", ".yaml", ".html", ".csv" };

    private readonly IChunker _chunker;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings;
    private readonly IVectorStore _store;
    private readonly ILogger<DocumentIngestor>? _logger;

    public DocumentIngestor(
        IChunker chunker,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        IVectorStore store,
        ILogger<DocumentIngestor>? logger = null)
    {
        _chunker = chunker;
        _embeddings = embeddings;
        _store = store;
        _logger = logger;
    }

    public async Task<int> IngestTextAsync(string source, string text, CancellationToken ct = default)
    {
        await _store.InitializeAsync(ct).ConfigureAwait(false);

        var pieces = _chunker.Chunk(text);
        if (pieces.Count == 0) return 0;

        var docId = Hash(source);
        var chunks = pieces
            .Select((t, i) => new DocumentChunk($"{docId}:{i}", docId, source, i, t))
            .ToList();

        var vectors = await _embeddings.GenerateAsync(chunks.Select(c => c.Text), cancellationToken: ct)
                                       .ConfigureAwait(false);

        if (vectors.Count != chunks.Count)
            throw new InvalidOperationException($"Embedding count {vectors.Count} != chunk count {chunks.Count}.");

        var embedded = chunks.Zip(vectors, (c, v) => new EmbeddedChunk(c, v.Vector));
        await _store.UpsertAsync(embedded, ct).ConfigureAwait(false);

        _logger?.LogInformation("Ingested {Count} chunks from {Source}", chunks.Count, source);
        return chunks.Count;
    }

    public async Task<int> IngestFileAsync(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Source file not found.", path);
        var text = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        return await IngestTextAsync(Path.GetFileName(path), text, ct).ConfigureAwait(false);
    }

    public async Task<int> IngestDirectoryAsync(string directory, string searchPattern = "*.*", CancellationToken ct = default)
    {
        if (!Directory.Exists(directory)) throw new DirectoryNotFoundException(directory);

        var total = 0;
        var files = Directory.EnumerateFiles(directory, searchPattern, SearchOption.AllDirectories)
            .Where(f => DefaultExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()));

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                total += await IngestFileAsync(file, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Skipped {File}", file);
            }
        }
        return total;
    }

    private static string Hash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
    }
}
