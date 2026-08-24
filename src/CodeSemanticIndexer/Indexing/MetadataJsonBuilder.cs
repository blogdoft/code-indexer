using System.Text.Json;

namespace CodeSemanticIndexer.Indexing;

/// <summary>
/// Builds the JSON stored in code_documents.metadata from a document's original JSON line.
/// The Semantic IR is preserved as-is - calls/reads/writes/controlFlow/relations/documentation/
/// attributes/parameters/fields/properties all stay available for the future RAG API - only
/// "embeddingText" is optionally dropped, since it already lives in its own column.
/// </summary>
public static class MetadataJsonBuilder
{
    public static string Build(JsonElement rawDocument, bool stripEmbeddingText)
    {
        if (!stripEmbeddingText || rawDocument.ValueKind != JsonValueKind.Object)
        {
            return rawDocument.GetRawText();
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in rawDocument.EnumerateObject())
            {
                if (property.NameEquals("embeddingText"))
                {
                    continue;
                }

                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
