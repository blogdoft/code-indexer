using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.OpenAI;
using CodeSemanticIndexer.Embeddings.OpenAICompatible;
using Microsoft.Extensions.DependencyInjection;

namespace CodeSemanticIndexer;

/// <summary>Wires the OpenAI provider module (OpenAI + generic OpenAI-compatible servers) into the composition root.</summary>
public static class OpenAiServiceCollectionExtensions
{
    /// <summary>
    /// Registers the "OpenAI" and "OpenAICompatible" <see cref="IEmbeddingProviderFactory"/>
    /// implementations, plus the named <see cref="HttpClient"/>s they resolve at creation time.
    /// </summary>
    public static IServiceCollection AddOpenAiEmbeddingProviders(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddSingleton<IEmbeddingProviderFactory, OpenAiEmbeddingProviderFactory>();
        services.AddSingleton<IEmbeddingProviderFactory, OpenAiCompatibleEmbeddingProviderFactory>();
        return services;
    }
}
