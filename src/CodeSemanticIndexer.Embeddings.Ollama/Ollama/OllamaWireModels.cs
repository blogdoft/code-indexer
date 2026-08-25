using System.Text.Json.Serialization;

namespace CodeSemanticIndexer.Embeddings.Ollama;

/// <summary>Request body for Ollama's <c>POST /api/embed</c> endpoint.</summary>
public sealed class OllamaEmbedRequest
{
    [JsonPropertyName("model")]
    public required string Model { get; init; }

    /// <summary>One or more input texts. Ollama returns one vector per input, in the same order.</summary>
    [JsonPropertyName("input")]
    public required IReadOnlyList<string> Input { get; init; }
}

/// <summary>Success response body for <c>POST /api/embed</c>.</summary>
public sealed class OllamaEmbedResponse
{
    [JsonPropertyName("model")]
    public string? Model { get; init; }

    /// <summary>Positionally aligned with the request's <c>input</c> array - no index field.</summary>
    [JsonPropertyName("embeddings")]
    public IReadOnlyList<float[]>? Embeddings { get; init; }
}

/// <summary>Error response body Ollama returns on non-2xx status codes.</summary>
public sealed class OllamaErrorResponse
{
    [JsonPropertyName("error")]
    public string? Error { get; init; }
}
