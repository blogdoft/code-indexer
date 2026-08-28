using System.Text.Json.Serialization;

namespace CodeSemanticIndexer.Embeddings.Http;

/// <summary>Request/response shapes for the OpenAI "POST /embeddings" wire format, shared by the
/// OpenAI and OpenAI-compatible providers.</summary>
internal sealed class OpenAiEmbeddingRequest
{
    [JsonPropertyName("model")]
    public required string Model { get; init; }

    [JsonPropertyName("input")]
    public required IReadOnlyList<string> Input { get; init; }
}

internal sealed class OpenAiEmbeddingResponse
{
    [JsonPropertyName("data")]
    public List<OpenAiEmbeddingDataItem>? Data { get; init; }

    [JsonPropertyName("model")]
    public string? Model { get; init; }
}

internal sealed class OpenAiEmbeddingDataItem
{
    [JsonPropertyName("index")]
    public int Index { get; init; }

    [JsonPropertyName("embedding")]
    public float[] ? Embedding { get; init; }
}

internal sealed class OpenAiErrorResponse
{
    [JsonPropertyName("error")]
    public OpenAiErrorDetail? Error { get; init; }
}

internal sealed class OpenAiErrorDetail
{
    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("code")]
    public string? Code { get; init; }
}
