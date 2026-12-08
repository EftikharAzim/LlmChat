namespace LlmChat.Core;

/// <summary>A single retrievable unit of a source document.</summary>
public sealed record DocumentChunk(
    string Id,
    string DocumentId,
    string Source,
    int Ordinal,
    string Text);

/// <summary>A chunk paired with its embedding vector, ready to persist.</summary>
public sealed record EmbeddedChunk(
    DocumentChunk Chunk,
    ReadOnlyMemory<float> Embedding);

/// <summary>A chunk returned from a similarity search, with its score.</summary>
public sealed record ScoredChunk(
    DocumentChunk Chunk,
    float Score);

/// <summary>A source the model cited when answering.</summary>
public sealed record Citation(
    int Index,
    string Source,
    int Ordinal,
    string Snippet);

/// <summary>The grounded answer plus the sources it was built from.</summary>
public sealed record RagAnswer(
    string Text,
    IReadOnlyList<Citation> Citations,
    bool Grounded);
