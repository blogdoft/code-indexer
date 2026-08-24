using CodeSemanticIndexer;
using CodeSemanticIndexer.Configuration;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Configuration;

public class EmbeddingOptionsValidatorTests
{
    private static EmbeddingOptions ValidOpenAiCompatible() => new()
    {
        Provider = "OpenAICompatible",
        Model = "BAAI/bge-m3",
        BaseUrl = "http://localhost:8080/v1",
    };

    [Fact]
    public void Should_NotThrow_When_OpenAiCompatibleConfigurationIsValid()
    {
        Should.NotThrow(() => EmbeddingOptionsValidator.Validate(ValidOpenAiCompatible()));
    }

    [Fact]
    public void Should_Throw_When_ProviderIsUnknown()
    {
        var options = ValidOpenAiCompatible();
        options.Provider = "SomethingElse";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_ProviderIsMissing()
    {
        var options = ValidOpenAiCompatible();
        options.Provider = "";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_ModelIsMissing()
    {
        var options = ValidOpenAiCompatible();
        options.Model = "";

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_OpenAiCompatibleHasNoBaseUrl()
    {
        var options = ValidOpenAiCompatible();
        options.BaseUrl = null;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_LocalHasNoModelPath()
    {
        var options = new EmbeddingOptions { Provider = "Local", Model = "bge-small", LocalModelPath = null };

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_DimensionsIsZeroOrNegative()
    {
        var options = ValidOpenAiCompatible();
        options.Dimensions = 0;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_BatchSizeIsNotPositive()
    {
        var options = ValidOpenAiCompatible();
        options.BatchSize = 0;

        Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
    }

    [Fact]
    public void Should_Throw_When_OpenAiHasNoApiKeyAnywhere()
    {
        var previous = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null);
            var options = new EmbeddingOptions { Provider = "OpenAI", Model = "text-embedding-3-small", ApiKey = null };

            Should.Throw<ConfigurationValidationException>(() => EmbeddingOptionsValidator.Validate(options));
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", previous);
        }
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
