using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Persistence;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace CodeSemanticIndexer.Indexing;

/// <summary>
/// Orchestrates one end-to-end run: stream documents from <see cref="ISemanticDocumentReader"/>,
/// skip what doesn't need embedding, generate embeddings in bounded batches through
/// <see cref="IEmbeddingGenerator"/>, and upsert the result through
/// <see cref="ICodeDocumentRepository"/>. Contains no I/O logic of its own for any of those three
/// concerns - only the sequencing, batching and change-detection policy between them.
/// </summary>
public sealed class SemanticIndexer
{
    private readonly ISemanticDocumentReader _reader;
    private readonly IEmbeddingGenerator _embeddingGenerator;
    private readonly ICodeDocumentRepository _repository;
    private readonly long _projectId;
    private readonly EmbeddingOptions _embeddingOptions;
    private readonly IndexingOptions _indexingOptions;
    private readonly ILogger<SemanticIndexer> _logger;

    public SemanticIndexer(
        ISemanticDocumentReader reader,
        IEmbeddingGenerator embeddingGenerator,
        ICodeDocumentRepository repository,
        long projectId,
        EmbeddingOptions embeddingOptions,
        IndexingOptions indexingOptions,
        ILogger<SemanticIndexer> logger)
    {
        _reader = reader;
        _embeddingGenerator = embeddingGenerator;
        _repository = repository;
        _projectId = projectId;
        _embeddingOptions = embeddingOptions;
        _indexingOptions = indexingOptions;
        _logger = logger;
    }

    public async Task<IndexingResult> RunAsync(string inputFile, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = new IndexingResult();

        await _repository.EnsureSchemaAsync(cancellationToken);

        long? embeddingModelId = null;
        if (_embeddingOptions.Dimensions is { } configuredDimensions)
        {
            embeddingModelId = await RegisterEmbeddingModelAsync(configuredDimensions, cancellationToken);
            result.EmbeddingDimensions = configuredDimensions;
        }

        var pending = new List<SemanticDocument>(_indexingOptions.BatchSize);

        await foreach (var readResult in _reader.ReadAsync(inputFile, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            switch (readResult)
            {
                case SemanticDocumentReadSuccess success:
                    result.DocumentsRead++;
                    pending.Add(success.Document);
                    break;

                case SemanticDocumentReadError error:
                    HandleParseError(error, result);
                    break;
            }

            if (pending.Count >= _indexingOptions.BatchSize)
            {
                embeddingModelId = await ProcessBatchAsync(pending, embeddingModelId, result, cancellationToken);
                pending.Clear();
            }
        }

        if (pending.Count > 0)
        {
            await ProcessBatchAsync(pending, embeddingModelId, result, cancellationToken);
        }

        result.Elapsed = stopwatch.Elapsed;
        return result;
    }

    private void HandleParseError(SemanticDocumentReadError error, IndexingResult result)
    {
        result.Failures++;
        if (_indexingOptions.ContinueOnError)
        {
            _logger.LogWarning("{Message}", error.Message);
            return;
        }

        throw new InvalidInputFileException(error.Message);
    }

    private async Task<long?> ProcessBatchAsync(
        List<SemanticDocument> batch,
        long? embeddingModelId,
        IndexingResult result,
        CancellationToken cancellationToken)
    {
        var candidates = DeduplicateById(FilterEmptyEmbeddingText(batch, result), result);
        if (candidates.Count == 0)
        {
            return embeddingModelId;
        }

        var hashes = candidates.ToDictionary(d => d.Id, d => EmbeddingTextHasher.Hash(d.EmbeddingText));
        var mustEmbed = await FilterUnchangedAsync(candidates, hashes, embeddingModelId, result, cancellationToken);
        if (mustEmbed.Count == 0)
        {
            return embeddingModelId;
        }

        var records = new List<CodeDocumentRecord>(mustEmbed.Count);

        foreach (var chunk in Chunk(mustEmbed, _embeddingOptions.BatchSize))
        {
            IReadOnlyList<EmbeddingResult> embeddings;
            try
            {
                embeddings = await _embeddingGenerator
                    .GenerateAsync(chunk.Select(d => d.EmbeddingText).ToArray(), cancellationToken)
                    ;
            }
            catch (EmbeddingGenerationException ex)
            {
                result.Failures += chunk.Count;
                if (_indexingOptions.ContinueOnError)
                {
                    _logger.LogError(
                        ex, "Failed to generate embeddings for {Count} document(s) starting at '{Id}'; skipping.", chunk.Count, chunk[0].Id);
                    continue;
                }

                throw;
            }

            var registeredModelId = await EnsureModelRegisteredAsync(embeddingModelId, embeddings[0].dimensions, result, cancellationToken)
                ;
            embeddingModelId = registeredModelId;

            AppendRecords(records, chunk, embeddings, hashes, registeredModelId, result);
        }

        if (records.Count > 0)
        {
            await WriteBatchAsync(records, result, cancellationToken);
        }

        return embeddingModelId;
    }

    private List<SemanticDocument> FilterEmptyEmbeddingText(List<SemanticDocument> batch, IndexingResult result)
    {
        var candidates = new List<SemanticDocument>(batch.Count);

        foreach (var doc in batch)
        {
            if (!string.IsNullOrWhiteSpace(doc.EmbeddingText))
            {
                candidates.Add(doc);
                continue;
            }

            if (_indexingOptions.SkipEmptyEmbeddingText)
            {
                _logger.LogWarning("Skipping document '{Id}' (line {Line}): embeddingText is empty.", doc.Id, doc.LineNumber);
                result.DocumentsSkippedEmpty++;
                continue;
            }

            result.Failures++;
            var message = $"Document '{doc.Id}' (line {doc.LineNumber}) has an empty embeddingText and Indexing:SkipEmptyEmbeddingText is false.";
            if (_indexingOptions.ContinueOnError)
            {
                _logger.LogWarning("{Message}", message);
                continue;
            }

            throw new InvalidInputFileException(message);
        }

        return candidates;
    }

    /// <summary>
    /// Keeps the last occurrence of each document Id within the batch, since a duplicate later in
    /// the input represents the more current version of that document. Without this, two documents
    /// sharing an Id in the same batch would crash the subsequent ToDictionary keyed by Id.
    /// </summary>
    private List<SemanticDocument> DeduplicateById(List<SemanticDocument> candidates, IndexingResult result)
    {
        var byId = new Dictionary<string, SemanticDocument>(candidates.Count);
        foreach (var doc in candidates)
        {
            if (byId.ContainsKey(doc.Id))
            {
                result.DocumentsDuplicate++;
                _logger.LogWarning("Duplicate document '{Id}' (line {Line}) found in the same batch; keeping the last occurrence.", doc.Id, doc.LineNumber);
            }

            byId[doc.Id] = doc;
        }

        return byId.Count == candidates.Count ? candidates : [.. byId.Values];
    }

    private async Task<List<SemanticDocument>> FilterUnchangedAsync(
        List<SemanticDocument> candidates,
        Dictionary<string, string> hashes,
        long? embeddingModelId,
        IndexingResult result,
        CancellationToken cancellationToken)
    {
        if (!_indexingOptions.SkipUnchanged || embeddingModelId is null)
        {
            return candidates;
        }

        var existing = await _repository
            .GetExistingDocumentHashesAsync(candidates.Select(d => d.Id).ToArray(), embeddingModelId.Value, cancellationToken)
            ;

        var mustEmbed = new List<SemanticDocument>(candidates.Count);
        foreach (var doc in candidates)
        {
            if (existing.TryGetValue(doc.Id, out var existingHash) && IsUnchanged(doc, hashes[doc.Id], existingHash))
            {
                result.DocumentsUnchanged++;
                continue;
            }

            mustEmbed.Add(doc);
        }

        return mustEmbed;
    }

    /// <summary>
    /// A document is unchanged if its source file's hash still matches what's stored - the
    /// cheapest, most direct signal, and the one that lets an unrelated comment/formatting edit
    /// elsewhere in the same file be distinguished from an edit that actually touches this document.
    /// Falls back to comparing embeddingText hashes when either side has no source hash (documents
    /// from an analyzer that doesn't report one, or rows written before this column was populated).
    /// </summary>
    private static bool IsUnchanged(SemanticDocument doc, string computedEmbeddingTextHash, ExistingDocumentHash existing) =>
        doc.SourceHash is not null && existing.sourceHash is not null
            ? existing.sourceHash == doc.SourceHash
            : existing.embeddingTextHash == computedEmbeddingTextHash;

    private async Task<long> EnsureModelRegisteredAsync(
        long? embeddingModelId, int observedDimensions, IndexingResult result, CancellationToken cancellationToken)
    {
        if (embeddingModelId is not null)
        {
            return embeddingModelId.Value;
        }

        var registered = await RegisterEmbeddingModelAsync(observedDimensions, cancellationToken);
        result.EmbeddingDimensions = observedDimensions;
        _logger.LogInformation("Observed embedding dimensions: {Dimensions}", observedDimensions);
        return registered;
    }

    private Task<long> RegisterEmbeddingModelAsync(int dimensions, CancellationToken cancellationToken) =>
        _repository.EnsureEmbeddingModelAsync(
            new EmbeddingModelInfo(_embeddingGenerator.Provider, _embeddingGenerator.Model, dimensions, _embeddingOptions.Normalize),
            cancellationToken);

    private void AppendRecords(
        List<CodeDocumentRecord> records,
        List<SemanticDocument> chunk,
        IReadOnlyList<EmbeddingResult> embeddings,
        Dictionary<string, string> hashes,
        long embeddingModelId,
        IndexingResult result)
    {
        var indexedAt = DateTimeOffset.UtcNow;

        for (var i = 0; i < chunk.Count; i++)
        {
            var doc = chunk[i];
            var embedding = embeddings[i];
            result.EmbeddingsGenerated++;

            records.Add(new CodeDocumentRecord(
                documentId: doc.Id,
                embeddingModelId: embeddingModelId,
                schemaVersion: doc.SchemaVersion,
                kind: doc.Kind,
                language: doc.Language,
                projectId: _projectId,
                @namespace: doc.Namespace,
                typeName: doc.TypeName,
                member: doc.Member,
                sourceFile: doc.SourceFile,
                sourceHash: doc.SourceHash,
                analyzedAt: doc.AnalyzedAt,
                embeddingText: doc.EmbeddingText,
                embeddingTextHash: hashes[doc.Id],
                embedding: embedding.vector,
                embeddingProvider: embedding.provider,
                embeddingDimensions: embedding.dimensions,
                metadataJson: MetadataJsonBuilder.Build(doc.RawDocument, _indexingOptions.StripEmbeddingTextFromMetadata),
                indexedAt: indexedAt));
        }
    }

    private async Task WriteBatchAsync(List<CodeDocumentRecord> records, IndexingResult result, CancellationToken cancellationToken)
    {
        try
        {
            await _repository.UpsertBatchAsync(records, cancellationToken);
            result.DocumentsIndexed += records.Count;
        }
        catch (DatabaseUnavailableException ex)
        {
            result.Failures += records.Count;
            if (_indexingOptions.ContinueOnError)
            {
                _logger.LogError(ex, "Failed to write {Count} document(s) to the database; they will not be retried this run.", records.Count);
                return;
            }

            throw;
        }
    }

    private static IEnumerable<List<SemanticDocument>> Chunk(List<SemanticDocument> source, int size)
    {
        for (var i = 0; i < source.Count; i += size)
        {
            yield return source.GetRange(i, Math.Min(size, source.Count - i));
        }
    }
}
