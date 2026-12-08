using LlmChat.Core;
using LlmChat.Rag;
using Microsoft.Extensions.AI;
using Xunit;

namespace LlmChat.Evals;

/// <summary>
/// Verifies the retrieval pipeline (chunker -> SQLite vector store -> cosine ranking)
/// with a deterministic bag-of-words embedder. No API key required, so this runs
/// everywhere and proves the math, not just that it compiles.
/// </summary>
public sealed class OfflineRetrievalTests
{
    [Fact]
    public async Task Search_ranks_the_topically_matching_chunk_first()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"llmchat-offline-{Guid.NewGuid():N}.db");
        try
        {
            var options = new RagOptions { DbPath = dbPath, ChunkSize = 400, ChunkOverlap = 0 };
            var chunker = new RecursiveTextChunker(options);
            var embedder = new BagOfWordsEmbedder();
            var store = new SqliteVectorStore(options);
            var ingestor = new DocumentIngestor(chunker, embedder, store);

            await ingestor.IngestTextAsync("planets.md", "Jupiter is the largest planet orbiting the sun.");
            await ingestor.IngestTextAsync("oceans.md", "The Pacific is the largest and deepest ocean on Earth.");
            await ingestor.IngestTextAsync("languages.md", "C sharp is a modern statically typed programming language.");

            Assert.Equal(3, await store.CountAsync());

            var q = await embedder.GenerateAsync(new[] { "which planet is the largest" });
            var results = await store.SearchAsync(q[0].Vector, topK: 3);

            Assert.NotEmpty(results);
            Assert.Equal("planets.md", results[0].Chunk.Source);
            Assert.True(results[0].Score > results[1].Score, "top hit should outscore the runner-up");
        }
        finally
        {
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Fact]
    public void Chunker_overlaps_consecutive_chunks()
    {
        var options = new RagOptions { ChunkSize = 200, ChunkOverlap = 40 };
        var chunker = new RecursiveTextChunker(options);
        var text = string.Join(' ', Enumerable.Range(1, 200).Select(i => $"word{i}"));

        var chunks = chunker.Chunk(text);

        Assert.True(chunks.Count > 1, "long text should split into multiple chunks");
        var tailOfFirst = chunks[0].Split(' ').TakeLast(3);
        var headOfSecond = chunks[1].Split(' ').Take(10);
        Assert.True(tailOfFirst.Intersect(headOfSecond).Any(), "consecutive chunks should overlap");
    }

    /// <summary>Deterministic embedder: cosine similarity reflects shared-word overlap.</summary>
    private sealed class BagOfWordsEmbedder : IEmbeddingGenerator<string, Embedding<float>>
    {
        private static readonly string[] Vocab =
        {
            "jupiter", "planet", "largest", "sun", "orbiting",
            "pacific", "ocean", "deepest", "earth",
            "sharp", "programming", "language", "typed", "modern", "which",
        };

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
            IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var result = new GeneratedEmbeddings<Embedding<float>>();
            foreach (var v in values)
            {
                var words = v.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                var vec = new float[Vocab.Length];
                for (var i = 0; i < Vocab.Length; i++)
                    vec[i] = words.Count(w => w.Contains(Vocab[i]));
                result.Add(new Embedding<float>(vec));
            }
            return Task.FromResult(result);
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
