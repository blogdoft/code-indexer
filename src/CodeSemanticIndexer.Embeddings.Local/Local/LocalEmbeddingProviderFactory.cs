using CodeSemanticIndexer.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeSemanticIndexer.Embeddings.Local;

/// <summary>Registers the "Local" (in-process ONNX) provider with the <see cref="EmbeddingGeneratorResolver"/>.</summary>
public sealed class LocalEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public string ProviderName => "Local";

    public void Validate(EmbeddingOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.LocalModelPath))
        {
            throw new ConfigurationValidationException("Embeddings:LocalModelPath is required when Embeddings:Provider is 'Local'.");
        }
    }

    public IEmbeddingGenerator Create(EmbeddingOptions options, IServiceProvider serviceProvider)
    {
        var loggerFactory = serviceProvider.GetRequiredService<ILoggerFactory>();
        return new LocalEmbeddingGenerator(options, loggerFactory.CreateLogger<LocalEmbeddingGenerator>());
    }
}
