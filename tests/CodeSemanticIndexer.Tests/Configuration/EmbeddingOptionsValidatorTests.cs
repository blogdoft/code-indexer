using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Configuration;

/// <summary>
/// Covers only the provider-agnostic rules in <see cref="EmbeddingOptionsValidator"/>.
/// Provider-specific rules (required BaseUrl, LocalModelPath, API key, ...) now live in each
/// provider module's own <c>IEmbeddingProviderFactory.Validate</c> and are tested alongside it
/// (see Embeddings/OpenAI, Embeddings/Ollama, Embeddings/Local).
/// </summary>
public class EmbeddingOptionsValidatorTests
{
    private static readonly string[] KnownProviders = ["OpenAI", "OpenAICompatible", "Ollama", "Local"];

    private static EmbeddingOptions ValidOptions() => new()
    {
        Provider = "OpenAICompatible",
        Model = "BAAI/bge-m3",
        BaseUrl = "http://localhost:8080/v1",
    };

    [Fact]
    public void Should_NotThrow_When_ConfigurationIsValid()
    {
        Should.NotThrow(() => EmbeddingOptionsValidator.Validate(ValidOptions(), KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_ProviderIsUnknown()
    {
        var options = ValidOptions();
        options.Provider = "SomethingElse";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_ProviderIsMissing()
    {
        var options = ValidOptions();
        options.Provider = "";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_ModelIsMissing()
    {
        var options = ValidOptions();
        options.Model = "";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_DimensionsIsZeroOrNegative()
    {
        var options = ValidOptions();
        options.Dimensions = 0;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_BatchSizeIsNotPositive()
    {
        var options = ValidOptions();
        options.BatchSize = 0;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_TimeoutSecondsIsNotPositive()
    {
        var options = ValidOptions();
        options.TimeoutSeconds = 0;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_Throw_When_MaxRetriesIsNegative()
    {
        var options = ValidOptions();
        options.MaxRetries = -1;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options, KnownProviders));
    }

    [Fact]
    public void Should_ResolveApiKeyFromEnvironmentVariable_When_ConfigurationApiKeyIsNull()
    {
        var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", "sk-from-env");
            var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = null };

            EmbeddingOptionsValidator.ResolveOpenAiApiKey(options).ShouldBe("sk-from-env");
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous);
        }
    }

    [Fact]
    public void Should_PreferConfigurationApiKey_When_BothConfigurationAndEnvironmentVariableSet()
    {
        var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", "sk-from-env");
            var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = "sk-from-config" };

            EmbeddingOptionsValidator.ResolveOpenAiApiKey(options).ShouldBe("sk-from-config");
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous);
        }
    }
}
