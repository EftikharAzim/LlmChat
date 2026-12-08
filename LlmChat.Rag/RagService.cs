using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using LlmChat.Core;
using Microsoft.Extensions.AI;

namespace LlmChat.Rag;

public sealed partial class RagService : IRagService
{
    public const string NotFoundMessage = "I couldn't find this in the provided documents.";

    private readonly IChatClient _chat;
    private readonly IEmbeddingGenerator<string, Embedding<float>> _embeddings;
    private readonly IVectorStore _store;
    private readonly RagOptions _options;

    public RagService(
        IChatClient chat,
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        IVectorStore store,
        RagOptions options)
    {
        _chat = chat;
        _embeddings = embeddings;
        _store = store;
        _options = options;
    }

    public async Task<RagAnswer> AskAsync(string question, int topK = 5, CancellationToken ct = default)
    {
        var hits = await RetrieveAsync(question, topK, ct).ConfigureAwait(false);
        if (hits.Count == 0)
            return new RagAnswer(NotFoundMessage, Array.Empty<Citation>(), Grounded: false);

        var messages = BuildPrompt(question, hits);
        var response = await _chat.GetResponseAsync(messages, cancellationToken: ct).ConfigureAwait(false);
        var text = response.Text ?? string.Empty;

        var grounded = !text.Contains(NotFoundMessage, StringComparison.OrdinalIgnoreCase);
        var citations = grounded ? ExtractCitations(text, hits) : Array.Empty<Citation>();
        return new RagAnswer(text, citations, grounded);
    }

    public async IAsyncEnumerable<string> AskStreamingAsync(
        string question, int topK = 5, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var hits = await RetrieveAsync(question, topK, ct).ConfigureAwait(false);
        if (hits.Count == 0)
        {
            yield return NotFoundMessage;
            yield break;
        }

        var messages = BuildPrompt(question, hits);
        await foreach (var update in _chat.GetStreamingResponseAsync(messages, cancellationToken: ct).ConfigureAwait(false))
        {
            if (!string.IsNullOrEmpty(update.Text))
                yield return update.Text;
        }
    }

    private async Task<IReadOnlyList<ScoredChunk>> RetrieveAsync(string question, int topK, CancellationToken ct)
    {
        await _store.InitializeAsync(ct).ConfigureAwait(false);

        var k = topK > 0 ? topK : _options.TopK;
        var embedded = await _embeddings.GenerateAsync(new[] { question }, cancellationToken: ct).ConfigureAwait(false);
        var queryVector = embedded[0].Vector;

        var hits = await _store.SearchAsync(queryVector, k, ct).ConfigureAwait(false);

        // Gate on the best score: weak top hit => treat as not in corpus.
        if (hits.Count == 0 || hits[0].Score < _options.ScoreThreshold)
            return Array.Empty<ScoredChunk>();

        return hits;
    }

    private static List<ChatMessage> BuildPrompt(string question, IReadOnlyList<ScoredChunk> hits)
    {
        var context = new StringBuilder();
        for (var i = 0; i < hits.Count; i++)
            context.AppendLine($"[{i + 1}] (source: {hits[i].Chunk.Source})\n{hits[i].Chunk.Text}\n");

        var system =
            "You answer questions strictly from the provided numbered context. " +
            "Cite the sources you use with bracketed numbers like [1] or [2]. " +
            "If the answer is not contained in the context, reply with EXACTLY: " +
            $"\"{NotFoundMessage}\" and nothing else. Do not use outside knowledge.";

        var user = $"Context:\n{context}\nQuestion: {question}";

        return new List<ChatMessage>
        {
            new(ChatRole.System, system),
            new(ChatRole.User, user),
        };
    }

    private static IReadOnlyList<Citation> ExtractCitations(string answer, IReadOnlyList<ScoredChunk> hits)
    {
        var used = new SortedSet<int>();
        foreach (Match m in CitationRegex().Matches(answer))
            if (int.TryParse(m.Groups[1].Value, out var n) && n >= 1 && n <= hits.Count)
                used.Add(n);

        return used.Select(n =>
        {
            var chunk = hits[n - 1].Chunk;
            var snippet = chunk.Text.Length <= 200 ? chunk.Text : chunk.Text[..200] + "…";
            return new Citation(n, chunk.Source, chunk.Ordinal, snippet);
        }).ToList();
    }

    [GeneratedRegex(@"\[(\d+)\]")]
    private static partial Regex CitationRegex();
}
