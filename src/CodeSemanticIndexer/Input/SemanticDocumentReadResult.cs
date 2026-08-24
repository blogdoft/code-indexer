namespace CodeSemanticIndexer.Input;

/// <summary>
/// One outcome of reading a single line from the JSONL file: either a successfully parsed
/// document, or a description of why the line could not be turned into one. Modeled as a
/// discriminated result (rather than throwing per-line) so the caller decides, via
/// <see cref="Configuration.IndexingOptions.ContinueOnError"/>, whether a bad line aborts the run.
/// </summary>
public abstract class SemanticDocumentReadResult
{
    private protected SemanticDocumentReadResult(long lineNumber)
    {
        LineNumber = lineNumber;
    }

    public long LineNumber { get; }
}

public sealed class SemanticDocumentReadSuccess : SemanticDocumentReadResult
{
    public SemanticDocumentReadSuccess(long lineNumber, SemanticDocument document)
        : base(lineNumber)
    {
        Document = document;
    }

    public SemanticDocument Document { get; }
}

public sealed class SemanticDocumentReadError : SemanticDocumentReadResult
{
    public SemanticDocumentReadError(long lineNumber, string message)
        : base(lineNumber)
    {
        Message = message;
    }

    public string Message { get; }
}
