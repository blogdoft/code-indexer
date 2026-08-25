using CodeSemanticIndexer.Configuration;

namespace CodeSemanticIndexer.Embeddings;

/// <summary>
/// Contributed by each embedding provider module (OpenAI, Ollama, Local, ...) to plug itself into
/// the application without the composition root ever branching on a concrete provider type. This
/// is the seam that gives provider selection real dependency inversion: the resolver depends only
/// on this interface, and adding a new provider module never requires changing this assembly.
/// </summary>
public interface IEmbeddingProviderFactory
{
    /// <summary>The value of Embeddings:Provider this factory handles (compared case-insensitively).</summary>
    string ProviderName { get; }

    /// <summary>
    /// Validates the provider-specific parts of <paramref name="options"/> (e.g. a required
    /// BaseUrl or API key). Throws <see cref="ConfigurationValidationException"/> on failure.
    /// Generic, provider-agnostic validation (Provider/Model/BatchSize/...) already happened in
    /// <see cref="EmbeddingOptionsValidator"/> before this is called.
    /// </summary>
    void Validate(EmbeddingOptions options);

    /// <summary>Constructs the <see cref="IEmbeddingGenerator"/> for this provider.</summary>
    IEmbeddingGenerator Create(EmbeddingOptions options, IServiceProvider serviceProvider);
}
