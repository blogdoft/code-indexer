using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace CodeSemanticIndexer.Input;

/// <summary>
/// Reads a JSON Lines file (one JSON object per line, NOT a JSON array) and yields one
/// <see cref="SemanticDocumentReadResult"/> per line via <see cref="IAsyncEnumerable{T}"/>,
/// so callers can process arbitrarily large files without loading them into memory.
/// </summary>
public sealed class JsonlSemanticDocumentReader : ISemanticDocumentReader
{
    private readonly ILogger<JsonlSemanticDocumentReader> _logger;

    public JsonlSemanticDocumentReader(ILogger<JsonlSemanticDocumentReader> logger)
    {
        _logger = logger;
    }

    public async IAsyncEnumerable<SemanticDocumentReadResult> ReadAsync(
        string path,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            throw new InputFileNotFoundException(path);
        }

        StreamReader reader;
        try
        {
            reader = new StreamReader(File.OpenRead(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidInputFileException($"Unable to read input file '{path}': {ex.Message}");
        }

        using (reader)
        {
            long lineNumber = 0;

            while (true)
            {
                string? line;
                try
                {
                    line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (IOException ex)
                {
                    throw new InvalidInputFileException($"I/O error reading '{path}' at line {lineNumber + 1}: {ex.Message}");
                }

                if (line is null)
                {
                    yield break;
                }

                lineNumber++;

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                yield return ParseLine(lineNumber, line);
            }
        }
    }

    private SemanticDocumentReadResult ParseLine(long lineNumber, string line)
    {
        JsonDocument parsed;
        try
        {
            parsed = JsonDocument.Parse(line);
        }
        catch (JsonException ex)
        {
            return new SemanticDocumentReadError(lineNumber, $"Invalid JSON at line {lineNumber}: {ex.Message}");
        }

        using (parsed)
        {
            var root = parsed.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return new SemanticDocumentReadError(
                    lineNumber, $"Line {lineNumber} is not a JSON object (found {root.ValueKind}).");
            }

            if (!TryGetRequiredString(root, "id", out var id, out var idError))
            {
                return new SemanticDocumentReadError(lineNumber, $"Line {lineNumber}: {idError}");
            }

            if (!TryGetRequiredString(root, "kind", out var kind, out var kindError))
            {
                return new SemanticDocumentReadError(lineNumber, $"Line {lineNumber}: {kindError}");
            }

            if (!TryGetRequiredString(root, "project", out var project, out var projectError))
            {
                return new SemanticDocumentReadError(lineNumber, $"Line {lineNumber}: {projectError}");
            }

            var document = new SemanticDocument
            {
                LineNumber = lineNumber,
                Id = id,
                Kind = kind,
                Project = project,
                Namespace = GetOptionalString(root, "namespace"),
                Language = GetOptionalString(root, "language"),
                TypeName = ResolveTypeName(root, kind),
                Member = GetOptionalString(root, "member"),
                SourceFile = GetOptionalNestedString(root, "source", "file"),
                SourceHash = GetOptionalString(root, "sourceHash"),
                AnalyzedAt = GetOptionalDateTimeOffset(root, "analyzedAt"),
                SchemaVersion = GetOptionalString(root, "schemaVersion"),
                EmbeddingText = GetOptionalString(root, "embeddingText") ?? string.Empty,
                RawDocument = root.Clone(),
            };

            return new SemanticDocumentReadSuccess(lineNumber, document);
        }
    }

    /// <summary>
    /// Type-name resolution is intentionally tolerant of schema evolution: known kinds use their
    /// documented field, and any future/unknown kind falls back to whichever of "type"/"fullName"
    /// is present rather than failing the whole document.
    /// </summary>
    private static string? ResolveTypeName(JsonElement root, string kind) => kind switch
    {
        "method" => GetOptionalString(root, "type"),
        "type" => GetOptionalString(root, "fullName"),
        _ => GetOptionalString(root, "type") ?? GetOptionalString(root, "fullName"),
    };

    private static bool TryGetRequiredString(JsonElement root, string propertyName, out string value, out string error)
    {
        if (!root.TryGetProperty(propertyName, out var property) || property.ValueKind == JsonValueKind.Null)
        {
            value = string.Empty;
            error = $"missing required field '{propertyName}'.";
            return false;
        }

        if (property.ValueKind != JsonValueKind.String)
        {
            value = string.Empty;
            error = $"field '{propertyName}' must be a string (found {property.ValueKind}).";
            return false;
        }

        var text = property.GetString() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            value = string.Empty;
            error = $"field '{propertyName}' must not be empty.";
            return false;
        }

        value = text;
        error = string.Empty;
        return true;
    }

    private static string? GetOptionalString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var property) || property.ValueKind is JsonValueKind.Null)
        {
            return null;
        }

        return property.ValueKind == JsonValueKind.String ? property.GetString() : null;
    }

    private static string? GetOptionalNestedString(JsonElement root, string objectPropertyName, string nestedPropertyName)
    {
        if (!root.TryGetProperty(objectPropertyName, out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return GetOptionalString(obj, nestedPropertyName);
    }

    private DateTimeOffset? GetOptionalDateTimeOffset(JsonElement root, string propertyName)
    {
        var text = GetOptionalString(root, propertyName);
        if (text is null)
        {
            return null;
        }

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            return value;
        }

        _logger.LogWarning("Field '{Property}' has an unparsable timestamp value '{Value}'; storing as null.", propertyName, text);
        return null;
    }
}
