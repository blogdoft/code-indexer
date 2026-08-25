using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings.Http;
using Microsoft.Extensions.Logging;

namespace CodeSemanticIndexer.Embeddings.OpenAI;

/// <summary>
/// Embedding provider for the official OpenAI embeddings API (never chat/completion - only
/// POST /v1/embeddings). API key comes from Embeddings:ApiKey or the OPENAI_API_KEY environment
/// variable, resolved by <see cref="EmbeddingOptionsValidator.ResolveOpenAiApiKey"/>.
/// </summary>
public sealed class OpenAiEmbeddingGenerator : OpenAiStyleEmbeddingGenerator
{
    private const string DefaultBaseUrl = "https://api.openai.com/v1/";

    public OpenAiEmbeddingGenerator(HttpClient httpClient, EmbeddingOptions options, ILogger<OpenAiEmbeddingGenerator> logger)
        : base(
            Configure(httpClient, options),
            provider: "OpenAI",
            model: options.Model,
            expectedDimensions: options.Dimensions,
            normalize: options.Normalize,
            maxRetries: options.MaxRetries,
            logger)
    {
    }

    private static HttpClient Configure(HttpClient httpClient, EmbeddingOptions options)
    {
        httpClient.BaseAddress = new Uri(NormalizeBaseUrl(options.BaseUrl ?? DefaultBaseUrl));
        httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
        ApplyBearerToken(httpClient, EmbeddingOptionsValidator.ResolveOpenAiApiKey(options));
        return httpClient;
    }

    private static string NormalizeBaseUrl(string baseUrl) => baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/";
}
