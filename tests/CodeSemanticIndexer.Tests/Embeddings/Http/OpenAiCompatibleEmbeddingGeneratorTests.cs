using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.OpenAICompatible;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using System.Net;

namespace CodeSemanticIndexer.Tests.Embeddings.Http;

public class OpenAiCompatibleEmbeddingGeneratorTests
{
    private static EmbeddingOptions Options(int? dimensions = null, int maxRetries = 3) => new()
    {
        Provider = "OpenAICompatible",
        Model = "test-model",
        BaseUrl = "http://localhost:8080/v1",
        Dimensions = dimensions,
        MaxRetries = maxRetries,
        Normalize = false,
    };

    private static string ResponseWithVector(params float[] vector) =>
        $$"""{"data":[{"index":0,"embedding":[{{string.Join(',', vector)}}]}]}""";

    [Fact]
    public async Task Should_ReturnVector_When_ProviderRespondsSuccessfully()
    {
        var handler = new StubHttpMessageHandler(() => StubHttpMessageHandler.JsonOk(ResponseWithVector(0.1f, 0.2f, 0.3f)));
        var generator = new OpenAiCompatibleEmbeddingGenerator(
            new HttpClient(handler), Options(dimensions: 3), NullLogger<OpenAiCompatibleEmbeddingGenerator>.Instance);

        var results = await generator.GenerateAsync(["hello"]);

        results.Count.ShouldBe(1);
        results[0].dimensions.ShouldBe(3);
        results[0].vector.ToArray().ShouldBe([0.1f, 0.2f, 0.3f]);
    }

    [Fact]
    public async Task Should_Throw_When_ReturnedDimensionsDoNotMatchConfiguredDimensions()
    {
        var handler = new StubHttpMessageHandler(() => StubHttpMessageHandler.JsonOk(ResponseWithVector(0.1f, 0.2f, 0.3f)));
        var generator = new OpenAiCompatibleEmbeddingGenerator(
            new HttpClient(handler), Options(dimensions: 1536), NullLogger<OpenAiCompatibleEmbeddingGenerator>.Instance);

        await Should.ThrowAsync<EmbeddingDimensionMismatchException>(() => generator.GenerateAsync(["hello"]));
    }

    [Fact]
    public async Task Should_RetryThenSucceed_When_FirstResponseIsTransient()
    {
        var handler = new StubHttpMessageHandler(
            () => StubHttpMessageHandler.Status(HttpStatusCode.ServiceUnavailable),
            () => StubHttpMessageHandler.JsonOk(ResponseWithVector(1f, 2f)));
        var generator = new OpenAiCompatibleEmbeddingGenerator(
            new HttpClient(handler), Options(dimensions: 2), NullLogger<OpenAiCompatibleEmbeddingGenerator>.Instance);

        var results = await generator.GenerateAsync(["hello"]);

        handler.RequestCount.ShouldBe(2);
        results[0].vector.ToArray().ShouldBe([1f, 2f]);
    }

    [Fact]
    public async Task Should_ThrowAfterExhaustingRetries_When_ProviderStaysUnavailable()
    {
        var handler = new StubHttpMessageHandler(
            () => StubHttpMessageHandler.Status(HttpStatusCode.ServiceUnavailable),
            () => StubHttpMessageHandler.Status(HttpStatusCode.ServiceUnavailable),
            () => StubHttpMessageHandler.Status(HttpStatusCode.ServiceUnavailable));
        var generator = new OpenAiCompatibleEmbeddingGenerator(
            new HttpClient(handler), Options(maxRetries: 2), NullLogger<OpenAiCompatibleEmbeddingGenerator>.Instance);

        await Should.ThrowAsync<EmbeddingGenerationException>(() => generator.GenerateAsync(["hello"]));
        handler.RequestCount.ShouldBe(3);
    }

    [Fact]
    public async Task Should_NotRetry_When_ResponseIsPermanentClientError()
    {
        var handler = new StubHttpMessageHandler(
            () => StubHttpMessageHandler.Status(HttpStatusCode.Unauthorized, """{"error":{"message":"invalid api key"}}"""));
        var generator = new OpenAiCompatibleEmbeddingGenerator(
            new HttpClient(handler), Options(), NullLogger<OpenAiCompatibleEmbeddingGenerator>.Instance);

        var ex = await Should.ThrowAsync<EmbeddingGenerationException>(() => generator.GenerateAsync(["hello"]));

        handler.RequestCount.ShouldBe(1);
        ex.Message.ShouldContain("invalid api key");
    }
}
