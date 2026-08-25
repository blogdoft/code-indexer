using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace CodeSemanticIndexer.Embeddings.Http;

/// <summary>
/// Base implementation for any provider speaking the OpenAI "POST {baseUrl}/embeddings" wire
/// format: the public OpenAI API itself, and any self-hosted/third-party server that mirrors it
/// (text-embeddings-inference, vLLM, LM Studio, llama.cpp server, etc). Owns retry-with-backoff
/// (via the shared <see cref="HttpRetryPolicy"/>) and dimension validation; provider-specific
/// classes only configure the <see cref="HttpClient"/> (base address, auth header).
/// </summary>
public abstract class OpenAiStyleEmbeddingGenerator : IEmbeddingGenerator
{
    private readonly HttpClient _httpClient;
    private readonly int? _expectedDimensions;
    private readonly bool _normalize;
    private readonly HttpRetryPolicy _retryPolicy;
    private int? _observedDimensions;

    protected OpenAiStyleEmbeddingGenerator(
        HttpClient httpClient,
        string provider,
        string model,
        int? expectedDimensions,
        bool normalize,
        int maxRetries,
        ILogger logger)
    {
        _httpClient = httpClient;
        Provider = provider;
        Model = model;
        _expectedDimensions = expectedDimensions;
        _normalize = normalize;
        _retryPolicy = new HttpRetryPolicy(provider, maxRetries, logger);
    }

    public string Provider { get; }

    public string Model { get; }

    public async Task<IReadOnlyList<EmbeddingResult>> GenerateAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken = default)
    {
        if (texts.Count == 0)
        {
            return [];
        }

        var request = new OpenAiEmbeddingRequest { Model = Model, Input = texts };

        var attempt = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            HttpResponseMessage response;
            try
            {
                response = await _httpClient
                    .PostAsJsonAsync("embeddings", request, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (!await _retryPolicy.ShouldRetryAsync(attempt, "request timed out", cancellationToken).ConfigureAwait(false))
                {
                    throw new EmbeddingGenerationException(
                        $"Embedding request to provider '{Provider}' timed out after {attempt + 1} attempt(s).",
                        wasTransient: true);
                }

                attempt++;
                continue;
            }
            catch (HttpRequestException ex)
            {
                if (!await _retryPolicy.ShouldRetryAsync(attempt, ex.Message, cancellationToken).ConfigureAwait(false))
                {
                    throw new EmbeddingGenerationException(
                        $"Embedding request to provider '{Provider}' failed after {attempt + 1} attempt(s): {ex.Message}",
                        wasTransient: true,
                        ex);
                }

                attempt++;
                continue;
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    return await ParseResponseAsync(response, texts.Count, cancellationToken).ConfigureAwait(false);
                }

                if (HttpRetryPolicy.IsTransientStatusCode(response.StatusCode))
                {
                    var body = await SafeReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
                    if (!await _retryPolicy.ShouldRetryAsync(attempt, $"HTTP {(int)response.StatusCode}: {body}", cancellationToken).ConfigureAwait(false))
                    {
                        throw new EmbeddingGenerationException(
                            $"Embedding provider '{Provider}' returned {(int)response.StatusCode} after {attempt + 1} attempt(s): {body}",
                            wasTransient: true);
                    }

                    attempt++;
                    continue;
                }

                // Permanent failure (400/401/403/404/422/...): fail fast, never retried.
                var errorMessage = await ExtractErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
                throw new EmbeddingGenerationException(
                    $"Embedding provider '{Provider}' rejected the request with HTTP {(int)response.StatusCode}: {errorMessage}",
                    wasTransient: false);
            }
        }
    }

    private async Task<IReadOnlyList<EmbeddingResult>> ParseResponseAsync(
        HttpResponseMessage response, int expectedCount, CancellationToken cancellationToken)
    {
        OpenAiEmbeddingResponse? parsed;
        try
        {
            parsed = await response.Content
                .ReadFromJsonAsync<OpenAiEmbeddingResponse>(cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new EmbeddingGenerationException(
                $"Embedding provider '{Provider}' returned a response that could not be parsed: {ex.Message}",
                wasTransient: false,
                ex);
        }

        if (parsed?.Data is null || parsed.Data.Count != expectedCount)
        {
            throw new EmbeddingGenerationException(
                $"Embedding provider '{Provider}' returned {parsed?.Data?.Count ?? 0} vector(s) for {expectedCount} input text(s).",
                wasTransient: false);
        }

        var ordered = new EmbeddingResult[expectedCount];
        foreach (var item in parsed.Data)
        {
            if (item.Embedding is null || item.Index < 0 || item.Index >= expectedCount)
            {
                throw new EmbeddingGenerationException(
                    $"Embedding provider '{Provider}' returned a malformed embedding entry (index {item.Index}).",
                    wasTransient: false);
            }

            var vector = item.Embedding;

            var dimensions = vector.Length;
            var expectedDimensions = _expectedDimensions ?? _observedDimensions;
            if (expectedDimensions is not null && expectedDimensions.Value != dimensions)
            {
                throw new EmbeddingDimensionMismatchException(Provider, Model, expectedDimensions.Value, dimensions);
            }

            _observedDimensions ??= dimensions;

            if (_normalize)
            {
                VectorMath.NormalizeInPlace(vector);
            }

            ordered[item.Index] = new EmbeddingResult(vector, Provider, Model, dimensions);
        }

        return ordered;
    }

    private static async Task<string> ExtractErrorMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await SafeReadBodyAsync(response, cancellationToken).ConfigureAwait(false);
        try
        {
            var error = System.Text.Json.JsonSerializer.Deserialize<OpenAiErrorResponse>(body);
            if (!string.IsNullOrWhiteSpace(error?.Error?.Message))
            {
                return error.Error!.Message!;
            }
        }
        catch (System.Text.Json.JsonException)
        {
            // Fall through to raw body below - not every OpenAI-compatible server wraps errors the same way.
        }

        return body;
    }

    private static async Task<string> SafeReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return $"<unable to read response body: {ex.Message}>";
        }
    }

    /// <summary>
    /// Applies a bearer token to the given client if one is present. Kept static/internal so both
    /// concrete providers configure auth identically without duplicating the header-setting code.
    /// </summary>
    protected static void ApplyBearerToken(HttpClient httpClient, string? apiKey)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }
    }
}
