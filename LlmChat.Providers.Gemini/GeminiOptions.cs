namespace LlmChat.Providers.Gemini;

/// <summary>Configuration for the Google Gemini provider. Bind from "Providers:Gemini".</summary>
public sealed class GeminiOptions
{
    public string ApiKey { get; set; } = "";

    /// <summary>Generation model. text-out chat model.</summary>
    public string ChatModel { get; set; } = "gemini-2.0-flash";

    /// <summary>Embedding model. 768-dim by default.</summary>
    public string EmbeddingModel { get; set; } = "text-embedding-004";

    public string? SystemPrompt { get; set; }
}
