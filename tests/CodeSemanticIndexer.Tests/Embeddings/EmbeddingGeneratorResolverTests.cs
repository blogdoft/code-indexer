using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using NSubstitute;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Embeddings;

public class EmbeddingGeneratorResolverTests
{
    private static IEmbeddingProviderFactory FakeFactory(string providerName, IEmbeddingGenerator? generator = null)
    {
        var factory = Substitute.For<IEmbeddingProviderFactory>();
        factory.ProviderName.Returns(providerName);
        factory.Create(Arg.Any<EmbeddingOptions>(), Arg.Any<IServiceProvider>())
            .Returns(generator ?? new FakeEmbeddingGenerator { Provider = providerName });
        return factory;
    }

    [Fact]
    public void Should_ResolveMatchingFactory_When_ProviderNameMatchesCaseInsensitively()
    {
        var openAi = FakeFactory("OpenAI");
        var local = FakeFactory("Local");
        var resolver = new EmbeddingGeneratorResolver([openAi, local], Substitute.For<IServiceProvider>());
        var options = new EmbeddingOptions { Provider = "openai", Model = "text-embedding-3-small", ApiKey = "sk-test" };

        var generator = resolver.Resolve(options);

        generator.Provider.ShouldBe("OpenAI");
        openAi.Received(1).Validate(options);
        local.DidNotReceive().Validate(Arg.Any<EmbeddingOptions>());
    }

    [Fact]
    public void Should_Throw_When_NoFactoryMatchesProvider()
    {
        var resolver = new EmbeddingGeneratorResolver([FakeFactory("OpenAI")], Substitute.For<IServiceProvider>());
        var options = new EmbeddingOptions { Provider = "Cohere", Model = "embed-v3" };

        Should.Throw<ConfigurationValidationException>(() => resolver.Resolve(options));
    }

    [Fact]
    public void Should_ThrowBeforeMatchingFactory_When_GenericValidationFails()
    {
        var factory = FakeFactory("OpenAI");
        var resolver = new EmbeddingGeneratorResolver([factory], Substitute.For<IServiceProvider>());
        var options = new EmbeddingOptions { Provider = "OpenAI", Model = "" };

        Should.Throw<ConfigurationValidationException>(() => resolver.Resolve(options));
        factory.DidNotReceive().Validate(Arg.Any<EmbeddingOptions>());
    }

    [Fact]
    public void Should_PropagateFactoryValidationFailure()
    {
        var factory = FakeFactory("OpenAI");
        factory.When(f => f.Validate(Arg.Any<EmbeddingOptions>()))
            .Do(_ => throw new ConfigurationValidationException("missing API key"));
        var resolver = new EmbeddingGeneratorResolver([factory], Substitute.For<IServiceProvider>());
        var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small" };

        Should.Throw<ConfigurationValidationException>(() => resolver.Resolve(options));
    }

    [Fact]
    public void KnownProviders_Should_ListEveryRegisteredFactory()
    {
        var resolver = new EmbeddingGeneratorResolver(
            [FakeFactory("OpenAI"), FakeFactory("Ollama"), FakeFactory("Local")], Substitute.For<IServiceProvider>());

        resolver.KnownProviders.ShouldBe(["OpenAI", "Ollama", "Local"], ignoreOrder: true);
    }
}
