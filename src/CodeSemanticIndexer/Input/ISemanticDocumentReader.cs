namespace CodeSemanticIndexer.Input;

/// <summary>
/// Streams a semantic-ir.jsonl file one line at a time, never buffering the whole file in memory.
/// </summary>
public interface ISemanticDocumentReader
{
    IAsyncEnumerable<SemanticDocumentReadResult> ReadAsync(
        string path,
        CancellationToken cancellationToken = default);
}
