using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings.Local;
using CodeSemanticIndexer.Embeddings.Ollama;
using CodeSemanticIndexer.Embeddings.OpenAI;
using CodeSemanticIndexer.Embeddings.OpenAICompatible;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Embeddings;

/// <summary>
/// Each provider module validates its own required configuration (moved out of the shared
/// <see cref="EmbeddingOptionsValidator"/> so that adding a provider never requires touching it -
/// see <see cref="Embeddings.IEmbeddingProviderFactory.Validate"/>).
/// </summary>
public class ProviderFactoryValidationTests
{
    [Fact]
    public void OpenAi_Should_Throw_When_NoApiKeyAnywhere()
    {
        var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
            var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = null };

            Should.Throw<ConfigurationValidationException>(() => new OpenAiEmbeddingProviderFactory().Validate(options));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous);
        }
    }

    [Fact]
    public void OpenAi_Should_NotThrow_When_ApiKeyIsConfigured()
    {
        var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = "sk-test" };

        Should.NotThrow(() => new OpenAiEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void OpenAiCompatible_Should_Throw_When_BaseUrlIsMissing()
    {
        var options = new EmbeddingOptions { Provider = "OpenAICompatible", Model = "BAAI/bge-m3", BaseUrl = null };

        Should.Throw<ConfigurationValidationException>(() => new OpenAiCompatibleEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void OpenAiCompatible_Should_NotThrow_When_BaseUrlIsConfigured()
    {
        var options = new EmbeddingOptions { Provider = "OpenAICompatible", Model = "BAAI/bge-m3", BaseUrl = "http://localhost:8080/v1" };

        Should.NotThrow(() => new OpenAiCompatibleEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void Ollama_Should_Throw_When_BaseUrlIsMissing()
    {
        var options = new EmbeddingOptions { Provider = "Ollama", Model = "bge-m3", BaseUrl = null };

        Should.Throw<ConfigurationValidationException>(() => new OllamaEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void Ollama_Should_NotThrow_When_BaseUrlIsConfigured()
    {
        var options = new EmbeddingOptions { Provider = "Ollama", Model = "bge-m3", BaseUrl = "http://localhost:11434" };

        Should.NotThrow(() => new OllamaEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void Local_Should_Throw_When_LocalModelPathIsMissing()
    {
        var options = new EmbeddingOptions { Provider = "Local", Model = "bge-small", LocalModelPath = null };

        Should.Throw<ConfigurationValidationException>(() => new LocalEmbeddingProviderFactory().Validate(options));
    }

    [Fact]
    public void Local_Should_NotThrow_When_LocalModelPathIsConfigured()
    {
        var options = new EmbeddingOptions { Provider = "Local", Model = "bge-small", LocalModelPath = "./models/bge-small" };

        Should.NotThrow(() => new LocalEmbeddingProviderFactory().Validate(options));
    }
}
