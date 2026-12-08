using LlmChat.Core;
using LlmChat.Providers.Gemini;
using LlmChat.Rag;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

// Usage:
//   dotnet run -- ingest <file-or-directory>
//   dotnet run -- ask "your question"
//   dotnet run                       (interactive REPL)

var config = new ConfigurationBuilder()
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables()
    .Build();

var apiKey = config["Providers:Gemini:ApiKey"]
             ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("Gemini API key not set. Configure it with:");
    Console.Error.WriteLine("  dotnet user-secrets set \"Providers:Gemini:ApiKey\" \"<key>\"");
    Console.Error.WriteLine("  or set the GEMINI_API_KEY environment variable.");
    return 1;
}

var services = new ServiceCollection();
services.AddGemini(new GeminiOptions
{
    ApiKey = apiKey,
    ChatModel = config["Providers:Gemini:ChatModel"] ?? "gemini-2.0-flash",
    EmbeddingModel = config["Providers:Gemini:EmbeddingModel"] ?? "text-embedding-004",
});
services.AddRag(new RagOptions { DbPath = config["Rag:DbPath"] ?? "llmchat.db" });

var provider = services.BuildServiceProvider();
var ingestor = provider.GetRequiredService<IDocumentIngestor>();
var rag = provider.GetRequiredService<IRagService>();

var command = args.Length > 0 ? args[0].ToLowerInvariant() : "repl";

switch (command)
{
    case "ingest":
        if (args.Length < 2) { Console.Error.WriteLine("Usage: ingest <file-or-directory>"); return 1; }
        await IngestAsync(args[1]);
        return 0;

    case "ask":
        if (args.Length < 2) { Console.Error.WriteLine("Usage: ask \"<question>\""); return 1; }
        await AskAsync(string.Join(' ', args[1..]));
        return 0;

    default:
        await ReplAsync();
        return 0;
}

async Task IngestAsync(string path)
{
    int count;
    if (Directory.Exists(path))
        count = await ingestor.IngestDirectoryAsync(path);
    else
        count = await ingestor.IngestFileAsync(path);
    Console.WriteLine($"Ingested {count} chunks from {path}.");
}

async Task AskAsync(string question)
{
    var answer = await rag.AskAsync(question);
    Console.WriteLine();
    Console.WriteLine(answer.Text);
    if (answer.Citations.Count > 0)
    {
        Console.WriteLine("\nSources:");
        foreach (var c in answer.Citations)
            Console.WriteLine($"  [{c.Index}] {c.Source} (chunk {c.Ordinal})");
    }
}

async Task ReplAsync()
{
    Console.WriteLine("LlmChat RAG — ask questions about your ingested documents. Type /exit to quit.");
    while (true)
    {
        Console.Write("\nYou > ");
        var input = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(input)) continue;
        if (input.Trim().Equals("/exit", StringComparison.OrdinalIgnoreCase)) break;

        Console.Write("Bot > ");
        await foreach (var token in rag.AskStreamingAsync(input))
            Console.Write(token);
        Console.WriteLine();
    }
}

public partial class Program { }
