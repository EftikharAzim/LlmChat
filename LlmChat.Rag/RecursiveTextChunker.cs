using LlmChat.Core;

namespace LlmChat.Rag;

/// <summary>
/// Splits text into overlapping, word-aligned chunks of roughly <see cref="RagOptions.ChunkSize"/>
/// characters. Paragraph boundaries are preferred; long paragraphs are packed greedily.
/// </summary>
public sealed class RecursiveTextChunker : IChunker
{
    private readonly int _chunkSize;
    private readonly int _overlap;

    public RecursiveTextChunker(RagOptions options)
    {
        _chunkSize = Math.Max(200, options.ChunkSize);
        _overlap = Math.Clamp(options.ChunkOverlap, 0, _chunkSize / 2);
    }

    public IReadOnlyList<string> Chunk(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();

        // Normalise whitespace and split into words.
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var chunks = new List<string>();
        var current = new List<string>();
        var length = 0;

        foreach (var word in words)
        {
            // +1 accounts for the joining space.
            if (length + word.Length + 1 > _chunkSize && current.Count > 0)
            {
                chunks.Add(string.Join(' ', current));
                current = CarryOverlap(current);
                length = current.Sum(w => w.Length + 1);
            }

            current.Add(word);
            length += word.Length + 1;
        }

        if (current.Count > 0)
            chunks.Add(string.Join(' ', current));

        return chunks;
    }

    private List<string> CarryOverlap(List<string> previous)
    {
        if (_overlap == 0) return new List<string>();

        var carried = new List<string>();
        var len = 0;
        for (var i = previous.Count - 1; i >= 0 && len < _overlap; i--)
        {
            carried.Insert(0, previous[i]);
            len += previous[i].Length + 1;
        }
        return carried;
    }
}
