using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.OpenAI;
using CodeSemanticIndexer.Embeddings.OpenAICompatible;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Embeddings;

public class EmbeddingGeneratorFactoryTests
{
    [Fact]
    public void Should_CreateOpenAiEmbeddingGenerator_When_ProviderIsOpenAI()
    {
        var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = "sk-test" };

        var generator = EmbeddingGeneratorFactory.Create(options, NullLoggerFactory.Instance, new HttpClient());

        generator.ShouldBeOfType<OpenAiEmbeddingGenerator>();
        generator.Provider.ShouldBe("OpenAI");
        generator.Model.ShouldBe("text-embedding-3-small");
    }

    [Fact]
    public void Should_CreateOpenAiCompatibleEmbeddingGenerator_When_ProviderIsOpenAICompatible()
    {
        var options = new EmbeddingOptions { Provider = "OpenAICompatible", Model = "BAAI/bge-m3", BaseUrl = "http://localhost:8080/v1" };

        var generator = EmbeddingGeneratorFactory.Create(options, NullLoggerFactory.Instance, new HttpClient());

        generator.ShouldBeOfType<OpenAiCompatibleEmbeddingGenerator>();
    }

    [Theory]
    [InlineData("openai")]
    [InlineData("OPENAI")]
    [InlineData("OpenAi")]
    public void Should_SelectProviderCaseInsensitively_When_ProviderNameHasDifferentCasing(string providerName)
    {
        var options = new EmbeddingOptions { Provider = providerName, Model = "text-embedding-3-small", ApiKey = "sk-test" };

        var generator = EmbeddingGeneratorFactory.Create(options, NullLoggerFactory.Instance, new HttpClient());

        generator.ShouldBeOfType<OpenAiEmbeddingGenerator>();
    }

    [Fact]
    public void Should_Throw_When_ProviderIsUnknown()
    {
        var options = new EmbeddingOptions { Provider = "Cohere", Model = "embed-v3" };

        Should.Throw<ConfigurationValidationException>(
            () => EmbeddingGeneratorFactory.Create(options, NullLoggerFactory.Instance, new HttpClient()));
    }
}
