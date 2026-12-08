using System.Text;
using LlmChat.Core;
using LlmChat.Providers.Gemini;
using LlmChat.Rag;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddUserSecrets<Program>(optional: true);

// --- Gemini provider (chat + embeddings) ---
var gemini = new GeminiOptions
{
    ApiKey = builder.Configuration["Providers:Gemini:ApiKey"]
             ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY")
             ?? throw new InvalidOperationException(
                 "Gemini API key not set. Use: dotnet user-secrets set \"Providers:Gemini:ApiKey\" \"<key>\" or env GEMINI_API_KEY."),
    ChatModel = builder.Configuration["Providers:Gemini:ChatModel"] ?? "gemini-2.0-flash",
    EmbeddingModel = builder.Configuration["Providers:Gemini:EmbeddingModel"] ?? "text-embedding-004",
};
builder.Services.AddGemini(gemini);

// --- RAG pipeline ---
var rag = new RagOptions
{
    DbPath = builder.Configuration["Rag:DbPath"] ?? "llmchat.db",
};
builder.Services.AddRag(rag);

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Ingest raw text into the corpus.
app.MapPost("/ingest", async (IngestRequest req, IDocumentIngestor ingestor, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Text))
        return Results.BadRequest(new { error = "text is required" });

    var count = await ingestor.IngestTextAsync(req.Source ?? "api-upload", req.Text, ct);
    return Results.Ok(new { chunks = count });
});

// Ask a grounded question; returns answer + citations.
app.MapPost("/chat", async (AskRequest req, IRagService svc, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Question))
        return Results.BadRequest(new { error = "question is required" });

    var answer = await svc.AskAsync(req.Question, req.TopK ?? 5, ct);
    return Results.Ok(answer);
});

// Stream the grounded answer token-by-token over Server-Sent Events.
app.MapPost("/chat/stream", async (AskRequest req, IRagService svc, HttpContext http, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(req.Question))
    {
        http.Response.StatusCode = StatusCodes.Status400BadRequest;
        await http.Response.WriteAsync("question is required", ct);
        return;
    }

    http.Response.ContentType = "text/event-stream";
    await foreach (var token in svc.AskStreamingAsync(req.Question, req.TopK ?? 5, ct))
    {
        await http.Response.WriteAsync($"data: {token.Replace("\n", "\\n")}\n\n", Encoding.UTF8, ct);
        await http.Response.Body.FlushAsync(ct);
    }
    await http.Response.WriteAsync("data: [DONE]\n\n", ct);
});

app.Run();

internal sealed record IngestRequest(string? Source, string Text);
internal sealed record AskRequest(string Question, int? TopK);

public partial class Program { }
