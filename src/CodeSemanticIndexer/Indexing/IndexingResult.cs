namespace CodeSemanticIndexer.Indexing;

/// <summary>Final counters for one indexing run, used both for the console summary and exit-code decisions.</summary>
public sealed class IndexingResult
{
    public long DocumentsRead { get; internal set; }

    public long DocumentsSkippedEmpty { get; internal set; }

    public long DocumentsUnchanged { get; internal set; }

    public long DocumentsDuplicate { get; internal set; }

    public long EmbeddingsGenerated { get; internal set; }

    public long DocumentsIndexed { get; internal set; }

    public long Failures { get; internal set; }

    public int? EmbeddingDimensions { get; internal set; }

    public TimeSpan Elapsed { get; internal set; }
}
