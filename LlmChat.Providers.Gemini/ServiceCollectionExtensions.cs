using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace LlmChat.Providers.Gemini;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers Gemini-backed <see cref="IChatClient"/> and
    /// <see cref="IEmbeddingGenerator{String, Embedding}"/> in DI.
    /// </summary>
    public static IServiceCollection AddGemini(this IServiceCollection services, GeminiOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.ApiKey);

        services.AddHttpClient("gemini-chat");
        services.AddHttpClient("gemini-embed");

        services.AddSingleton<IChatClient>(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("gemini-chat");
            return new GeminiChatClient(http, options.ApiKey, options.ChatModel, options.SystemPrompt);
        });

        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient("gemini-embed");
            return new GeminiEmbeddingGenerator(http, options.ApiKey, options.EmbeddingModel);
        });

        return services;
    }
}
