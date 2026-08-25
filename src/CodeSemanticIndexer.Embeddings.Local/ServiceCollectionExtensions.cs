using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.Local;
using Microsoft.Extensions.DependencyInjection;

namespace CodeSemanticIndexer;

/// <summary>Wires the in-process ONNX ("Local") provider module into the composition root.</summary>
public static class LocalServiceCollectionExtensions
{
    /// <summary>Registers the "Local" <see cref="IEmbeddingProviderFactory"/>.</summary>
    public static IServiceCollection AddLocalEmbeddingProvider(this IServiceCollection services)
    {
        services.AddSingleton<IEmbeddingProviderFactory, LocalEmbeddingProviderFactory>();
        return services;
    }
}
