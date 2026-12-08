namespace LlmChat.Rag;

public sealed class RagOptions
{
    /// <summary>SQLite file backing the vector store.</summary>
    public string DbPath { get; set; } = "llmchat.db";

    /// <summary>Target chunk size in characters.</summary>
    public int ChunkSize { get; set; } = 1000;

    /// <summary>Overlap between consecutive chunks, in characters.</summary>
    public int ChunkOverlap { get; set; } = 150;

    /// <summary>Number of chunks retrieved per query.</summary>
    public int TopK { get; set; } = 5;

    /// <summary>Minimum cosine similarity for the top hit; below this the answer is treated as "not in documents".</summary>
    public double ScoreThreshold { get; set; } = 0.55;
}
