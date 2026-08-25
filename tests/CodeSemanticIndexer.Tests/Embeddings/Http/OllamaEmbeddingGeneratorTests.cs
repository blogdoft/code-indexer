using System.Net;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Embeddings.Ollama;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Embeddings.Http;

public class OllamaEmbeddingGeneratorTests
{
    private static EmbeddingOptions Options(int? dimensions = null, int maxRetries = 3) => new()
    {
        Provider = "Ollama",
        Model = "bge-m3",
        BaseUrl = "http://localhost:11434",
        Dimensions = dimensions,
        MaxRetries = maxRetries,
        Normalize = false,
    };

    private static string ResponseWithEmbeddings(params float[][] vectors) =>
        $$"""{"model":"bge-m3","embeddings":[{{string.Join(',', vectors.Select(v => $"[{string.Join(',', v)}]"))}}]}""";

    [Fact]
    public void Should_Throw_When_BaseUrlIsMissing()
    {
        var options = Options();
        options.BaseUrl = null;

        Should.Throw<ConfigurationValidationException>(
            () => new OllamaEmbeddingGenerator(new HttpClient(), options, NullLogger<OllamaEmbeddingGenerator>.Instance));
    }

    [Fact]
    public async Task Should_ReturnVectorsPositionally_When_ProviderRespondsSuccessfully()
    {
        var handler = new StubHttpMessageHandler(() => StubHttpMessageHandler.JsonOk(ResponseWithEmbeddings([0.1f, 0.2f], [0.3f, 0.4f])));
        var generator = new OllamaEmbeddingGenerator(new HttpClient(handler), Options(dimensions: 2), NullLogger<OllamaEmbeddingGenerator>.Instance);

        var results = await generator.GenerateAsync(["hello", "world"]);

        results.Count.ShouldBe(2);
        results[0].Vector.ToArray().ShouldBe([0.1f, 0.2f]);
        results[1].Vector.ToArray().ShouldBe([0.3f, 0.4f]);
    }

    [Fact]
    public async Task Should_Throw_When_ReturnedDimensionsDoNotMatchConfiguredDimensions()
    {
        var handler = new StubHttpMessageHandler(() => StubHttpMessageHandler.JsonOk(ResponseWithEmbeddings([0.1f, 0.2f, 0.3f])));
        var generator = new OllamaEmbeddingGenerator(new HttpClient(handler), Options(dimensions: 1024), NullLogger<OllamaEmbeddingGenerator>.Instance);

        await Should.ThrowAsync<EmbeddingDimensionMismatchException>(() => generator.GenerateAsync(["hello"]));
    }

    [Fact]
    public async Task Should_RetryThenSucceed_When_FirstResponseIsTransient()
    {
        var handler = new StubHttpMessageHandler(
            () => StubHttpMessageHandler.Status(HttpStatusCode.ServiceUnavailable),
            () => StubHttpMessageHandler.JsonOk(ResponseWithEmbeddings([1f, 2f])));
        var generator = new OllamaEmbeddingGenerator(new HttpClient(handler), Options(dimensions: 2), NullLogger<OllamaEmbeddingGenerator>.Instance);

        var results = await generator.GenerateAsync(["hello"]);

        handler.RequestCount.ShouldBe(2);
        results[0].Vector.ToArray().ShouldBe([1f, 2f]);
    }

    [Fact]
    public async Task Should_NotRetry_When_ResponseIsPermanentClientError()
    {
        var handler = new StubHttpMessageHandler(
            () => StubHttpMessageHandler.Status(HttpStatusCode.NotFound, """{"error":"model 'bge-m3' not found"}"""));
        var generator = new OllamaEmbeddingGenerator(new HttpClient(handler), Options(), NullLogger<OllamaEmbeddingGenerator>.Instance);

        var ex = await Should.ThrowAsync<EmbeddingGenerationException>(() => generator.GenerateAsync(["hello"]));

        handler.RequestCount.ShouldBe(1);
        ex.Message.ShouldContain("not found");
    }
}
