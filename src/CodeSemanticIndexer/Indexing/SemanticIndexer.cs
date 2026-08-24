using System.Diagnostics;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Persistence;
using Microsoft.Extensions.Logging;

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
    private readonly EmbeddingOptions _embeddingOptions;
    private readonly IndexingOptions _indexingOptions;
    private readonly ILogger<SemanticIndexer> _logger;

    public SemanticIndexer(
        ISemanticDocumentReader reader,
        IEmbeddingGenerator embeddingGenerator,
        ICodeDocumentRepository repository,
        EmbeddingOptions embeddingOptions,
        IndexingOptions indexingOptions,
        ILogger<SemanticIndexer> logger)
    {
        _reader = reader;
        _embeddingGenerator = embeddingGenerator;
        _repository = repository;
        _embeddingOptions = embeddingOptions;
        _indexingOptions = indexingOptions;
        _logger = logger;
    }

    public async Task<IndexingResult> RunAsync(string inputFile, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var result = new IndexingResult();

        await _repository.EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);

        string? embeddingModelId = null;
        if (_embeddingOptions.Dimensions is { } configuredDimensions)
        {
            embeddingModelId = await RegisterEmbeddingModelAsync(configuredDimensions, cancellationToken).ConfigureAwait(false);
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
                embeddingModelId = await ProcessBatchAsync(pending, embeddingModelId, result, cancellationToken).ConfigureAwait(false);
                pending.Clear();
            }
        }

        if (pending.Count > 0)
        {
            await ProcessBatchAsync(pending, embeddingModelId, result, cancellationToken).ConfigureAwait(false);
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

    private async Task<string?> ProcessBatchAsync(
        List<SemanticDocument> batch,
        string? embeddingModelId,
        IndexingResult result,
        CancellationToken cancellationToken)
    {
        var candidates = FilterEmptyEmbeddingText(batch, result);
        if (candidates.Count == 0)
        {
            return embeddingModelId;
        }

        var hashes = candidates.ToDictionary(d => d.Id, d => EmbeddingTextHasher.Hash(d.EmbeddingText));
        var mustEmbed = await FilterUnchangedAsync(candidates, hashes, embeddingModelId, result, cancellationToken).ConfigureAwait(false);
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
                    .ConfigureAwait(false);
            }
            catch (EmbeddingDimensionMismatchException)
            {
                // Always fatal: a dimension mismatch means the model changed under us or the
                // configuration is wrong, and every subsequent document would fail identically.
                throw;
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

            embeddingModelId = await EnsureModelRegisteredAsync(embeddingModelId, embeddings[0].Dimensions, result, cancellationToken)
                .ConfigureAwait(false);

            AppendRecords(records, chunk, embeddings, hashes, embeddingModelId, result);
        }

        if (records.Count > 0)
        {
            await WriteBatchAsync(records, result, cancellationToken).ConfigureAwait(false);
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

    private async Task<List<SemanticDocument>> FilterUnchangedAsync(
        List<SemanticDocument> candidates,
        Dictionary<string, string> hashes,
        string? embeddingModelId,
        IndexingResult result,
        CancellationToken cancellationToken)
    {
        if (!_indexingOptions.SkipUnchanged || embeddingModelId is null)
        {
            return candidates;
        }

        var existing = await _repository
            .GetExistingEmbeddingTextHashesAsync(candidates.Select(d => d.Id).ToArray(), embeddingModelId, cancellationToken)
            .ConfigureAwait(false);

        var mustEmbed = new List<SemanticDocument>(candidates.Count);
        foreach (var doc in candidates)
        {
            if (existing.TryGetValue(doc.Id, out var existingHash) && existingHash == hashes[doc.Id])
            {
                result.DocumentsUnchanged++;
                continue;
            }

            mustEmbed.Add(doc);
        }

        return mustEmbed;
    }

    private async Task<string> EnsureModelRegisteredAsync(
        string? embeddingModelId, int observedDimensions, IndexingResult result, CancellationToken cancellationToken)
    {
        if (embeddingModelId is not null)
        {
            return embeddingModelId;
        }

        var registered = await RegisterEmbeddingModelAsync(observedDimensions, cancellationToken).ConfigureAwait(false);
        result.EmbeddingDimensions = observedDimensions;
        _logger.LogInformation("Observed embedding dimensions: {Dimensions}", observedDimensions);
        return registered;
    }

    private async Task<string> RegisterEmbeddingModelAsync(int dimensions, CancellationToken cancellationToken)
    {
        var id = EmbeddingModelInfo.ComputeId(_embeddingGenerator.Provider, _embeddingGenerator.Model, dimensions);
        await _repository.EnsureEmbeddingModelAsync(
            new EmbeddingModelInfo(id, _embeddingGenerator.Provider, _embeddingGenerator.Model, dimensions, _embeddingOptions.Normalize),
            cancellationToken).ConfigureAwait(false);
        return id;
    }

    private void AppendRecords(
        List<CodeDocumentRecord> records,
        List<SemanticDocument> chunk,
        IReadOnlyList<EmbeddingResult> embeddings,
        Dictionary<string, string> hashes,
        string embeddingModelId,
        IndexingResult result)
    {
        var indexedAt = DateTimeOffset.UtcNow;

        for (var i = 0; i < chunk.Count; i++)
        {
            var doc = chunk[i];
            var embedding = embeddings[i];
            result.EmbeddingsGenerated++;

            records.Add(new CodeDocumentRecord(
                Id: doc.Id,
                EmbeddingModelId: embeddingModelId,
                SchemaVersion: doc.SchemaVersion,
                Kind: doc.Kind,
                Language: doc.Language,
                Project: doc.Project,
                Namespace: doc.Namespace,
                TypeName: doc.TypeName,
                Member: doc.Member,
                SourceFile: doc.SourceFile,
                SourceHash: doc.SourceHash,
                AnalyzedAt: doc.AnalyzedAt,
                EmbeddingText: doc.EmbeddingText,
                EmbeddingTextHash: hashes[doc.Id],
                Embedding: embedding.Vector,
                EmbeddingProvider: embedding.Provider,
                EmbeddingDimensions: embedding.Dimensions,
                MetadataJson: MetadataJsonBuilder.Build(doc.RawDocument, _indexingOptions.StripEmbeddingTextFromMetadata),
                IndexedAt: indexedAt));
        }
    }

    private async Task WriteBatchAsync(List<CodeDocumentRecord> records, IndexingResult result, CancellationToken cancellationToken)
    {
        try
        {
            await _repository.UpsertBatchAsync(records, cancellationToken).ConfigureAwait(false);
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
