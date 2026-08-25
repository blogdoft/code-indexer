using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.Ollama;
using Microsoft.Extensions.DependencyInjection;

namespace CodeSemanticIndexer;

/// <summary>Wires the native Ollama provider module into the composition root.</summary>
public static class OllamaServiceCollectionExtensions
{
    /// <summary>Registers the "Ollama" <see cref="IEmbeddingProviderFactory"/> and its named <see cref="HttpClient"/>.</summary>
    public static IServiceCollection AddOllamaEmbeddingProvider(this IServiceCollection services)
    {
        services.AddHttpClient();
        services.AddSingleton<IEmbeddingProviderFactory, OllamaEmbeddingProviderFactory>();
        return services;
    }
}
