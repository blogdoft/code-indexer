using CodeSemanticIndexer.Migrations;
using Dapper;
using Npgsql;
using Pgvector;

namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// PostgreSQL + pgvector implementation of <see cref="ICodeDocumentRepository"/>, using Dapper for
/// all SQL. Each upsert batch runs as one transaction with one Dapper <c>ExecuteAsync</c> call per
/// record - simpler and more idiomatic than hand-rolled ADO.NET batching, at the cost of one
/// round trip per record instead of one per batch (acceptable for the batch sizes this CLI uses).
/// <see cref="VectorTypeHandler"/> is registered once (statically) so the pgvector CLR type can be
/// passed as a plain Dapper parameter; <c>metadata</c> (jsonb) needs no such handler - it is bound
/// as a plain string with a <c>::jsonb</c> cast in the SQL text.
/// <see cref="EnsureEmbeddingModelAsync"/> also creates a dedicated HNSW index for every embedding
/// model the first time it is registered - see the method's own doc comment.
/// </summary>
public sealed class CodeDocumentRepository : ICodeDocumentRepository
{
    private const string UpsertSql =
        """
        INSERT INTO code_documents (
            document_id, embedding_model_id, schema_version, kind, language, project_id,
            namespace, type_name, member, source_file, source_hash, analyzed_at,
            embedding_text, embedding_text_hash, embedding, embedding_provider,
            embedding_dimensions, metadata, indexed_at
        ) VALUES (
            @DocumentId, @EmbeddingModelId, @SchemaVersion, @Kind, @Language, @ProjectId,
            @Namespace, @TypeName, @Member, @SourceFile, @SourceHash, @AnalyzedAt,
            @EmbeddingText, @EmbeddingTextHash, @Embedding, @EmbeddingProvider,
            @EmbeddingDimensions, @Metadata::jsonb, @IndexedAt
        )
        ON CONFLICT (document_id, embedding_model_id) DO UPDATE SET
            schema_version = EXCLUDED.schema_version,
            kind = EXCLUDED.kind,
            language = EXCLUDED.language,
            project_id = EXCLUDED.project_id,
            namespace = EXCLUDED.namespace,
            type_name = EXCLUDED.type_name,
            member = EXCLUDED.member,
            source_file = EXCLUDED.source_file,
            source_hash = EXCLUDED.source_hash,
            analyzed_at = EXCLUDED.analyzed_at,
            embedding_text = EXCLUDED.embedding_text,
            embedding_text_hash = EXCLUDED.embedding_text_hash,
            embedding = EXCLUDED.embedding,
            embedding_provider = EXCLUDED.embedding_provider,
            embedding_dimensions = EXCLUDED.embedding_dimensions,
            metadata = EXCLUDED.metadata,
            indexed_at = EXCLUDED.indexed_at;
        """;

    private const string EnsureEmbeddingModelSql =
        """
        INSERT INTO embedding_models (provider, model, dimensions, normalized)
        VALUES (@Provider, @Model, @Dimensions, @Normalized)
        ON CONFLICT (provider, model, dimensions) DO UPDATE SET normalized = EXCLUDED.normalized
        RETURNING id, (xmax = 0) AS inserted;
        """;

    private const string GetExistingHashesSql =
        """
        SELECT document_id, embedding_text_hash, source_hash
        FROM code_documents
        WHERE embedding_model_id = @EmbeddingModelId AND document_id = ANY(@DocumentIds);
        """;

    private readonly NpgsqlDataSource _dataSource;
    private readonly DatabaseMigrator _migrator;

    static CodeDocumentRepository()
    {
        VectorTypeHandler.Register();
    }

    public CodeDocumentRepository(NpgsqlDataSource dataSource, DatabaseMigrator migrator)
    {
        _dataSource = dataSource;
        _migrator = migrator;
    }

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        _migrator.Apply();

        // The "vector" extension may not have existed yet when this data source's connections
        // first resolved the server's type catalog (e.g. on a brand-new database). Reload it so
        // the "vector" CLR<->PG type mapping registered by UseVector() actually resolves.
        await _dataSource.ReloadTypesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<long> EnsureEmbeddingModelAsync(EmbeddingModelInfo model, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        var (id, inserted) = await ExecuteAsync(() => connection.QuerySingleAsync<(long Id, bool Inserted)>(
            new CommandDefinition(
                EnsureEmbeddingModelSql,
                new { model.Provider, model.Model, model.Dimensions, model.Normalized },
                cancellationToken: cancellationToken))).ConfigureAwait(false);

        if (inserted)
        {
            // A brand-new embedding_models row means a dimensionality/model that has never been
            // queried before - build its dedicated ANN index now, while code_documents has no rows
            // for it yet (or very few), instead of leaving it to a manual step. "embedding" has no
            // declared dimension (see InitialSchema migration), so the index expression casts to
            // this model's fixed dimensions, and is scoped to this model's id via a partial WHERE -
            // both required for pgvector's HNSW to accept the otherwise-unconstrained column. See
            // README.md "pgvector indexing strategy".
            await ExecuteAsync(() => connection.ExecuteAsync(
                new CommandDefinition(BuildEmbeddingHnswIndexSql(id, model.Dimensions), cancellationToken: cancellationToken)))
                .ConfigureAwait(false);
        }

        return id;
    }

    private static string BuildEmbeddingHnswIndexSql(long embeddingModelId, int dimensions) =>
        $"""
        CREATE INDEX IF NOT EXISTS ix_code_documents_embedding_hnsw_{embeddingModelId}
            ON code_documents USING hnsw ((embedding::vector({dimensions})) vector_cosine_ops)
            WHERE embedding_model_id = {embeddingModelId};
        """;

    public async Task<IReadOnlyDictionary<string, ExistingDocumentHash>> GetExistingDocumentHashesAsync(
        IReadOnlyCollection<string> documentIds,
        long embeddingModelId,
        CancellationToken cancellationToken = default)
    {
        if (documentIds.Count == 0)
        {
            return new Dictionary<string, ExistingDocumentHash>();
        }

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        var rows = await ExecuteAsync(() => connection.QueryAsync<(string DocumentId, string EmbeddingTextHash, string? SourceHash)>(
            new CommandDefinition(
                GetExistingHashesSql,
                new { EmbeddingModelId = embeddingModelId, DocumentIds = documentIds.ToArray() },
                cancellationToken: cancellationToken))).ConfigureAwait(false);

        return rows.ToDictionary(row => row.DocumentId, row => new ExistingDocumentHash(row.EmbeddingTextHash, row.SourceHash));
    }

    public async Task UpsertBatchAsync(
        IReadOnlyCollection<CodeDocumentRecord> records,
        CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
        {
            return;
        }

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            foreach (var record in records)
            {
                await ExecuteAsync(() => connection.ExecuteAsync(
                    new CommandDefinition(UpsertSql, ToUpsertParameters(record), transaction, cancellationToken: cancellationToken)))
                    .ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private static object ToUpsertParameters(CodeDocumentRecord record) => new
    {
        record.DocumentId,
        record.EmbeddingModelId,
        record.SchemaVersion,
        record.Kind,
        record.Language,
        record.ProjectId,
        record.Namespace,
        record.TypeName,
        record.Member,
        record.SourceFile,
        record.SourceHash,
        record.AnalyzedAt,
        record.EmbeddingText,
        record.EmbeddingTextHash,
        Embedding = new Vector(record.Embedding),
        record.EmbeddingProvider,
        record.EmbeddingDimensions,
        Metadata = record.MetadataJson,
        record.IndexedAt,
    };

    private async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException($"Could not connect to PostgreSQL: {ex.Message}", ex);
        }
    }

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (NpgsqlException ex)
        {
            throw new DatabaseUnavailableException($"PostgreSQL operation failed: {ex.Message}", ex);
        }
    }
}
