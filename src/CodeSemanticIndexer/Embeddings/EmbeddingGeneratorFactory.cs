using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings.Local;
using CodeSemanticIndexer.Embeddings.OpenAI;
using CodeSemanticIndexer.Embeddings.OpenAICompatible;
using Microsoft.Extensions.Logging;

namespace CodeSemanticIndexer.Embeddings;

/// <summary>
/// Selects and constructs the configured <see cref="IEmbeddingGenerator"/>. This is the single
/// place in the application that knows the mapping from Embeddings:Provider to a concrete type;
/// nothing else branches on the provider name.
/// </summary>
public static class EmbeddingGeneratorFactory
{
    public static IEmbeddingGenerator Create(EmbeddingOptions options, ILoggerFactory loggerFactory, HttpClient httpClient)
    {
        EmbeddingOptionsValidator.Validate(options);

        return options.Provider.ToUpperInvariant() switch
        {
            "OPENAI" => new OpenAiEmbeddingGenerator(httpClient, options, loggerFactory.CreateLogger<OpenAiEmbeddingGenerator>()),
            "OPENAICOMPATIBLE" => new OpenAiCompatibleEmbeddingGenerator(httpClient, options, loggerFactory.CreateLogger<OpenAiCompatibleEmbeddingGenerator>()),
            "LOCAL" => new LocalEmbeddingGenerator(options, loggerFactory.CreateLogger<LocalEmbeddingGenerator>()),
            _ => throw new ConfigurationValidationException(
                $"Unknown Embeddings:Provider '{options.Provider}'. Known providers: {string.Join(", ", EmbeddingOptionsValidator.KnownProviders)}."),
        };
    }
}
