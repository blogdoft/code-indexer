using CodeSemanticIndexer.Migrations;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace CodeSemanticIndexer.Persistence;

/// <summary>
/// PostgreSQL + pgvector implementation of <see cref="ICodeDocumentRepository"/>, using Npgsql
/// directly (no ORM) with a single <see cref="NpgsqlBatch"/> per document batch so an N-document
/// batch costs one round trip instead of N.
/// </summary>
public sealed class PostgresCodeDocumentRepository : ICodeDocumentRepository
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly SqlMigrationRunner _migrationRunner;

    public PostgresCodeDocumentRepository(NpgsqlDataSource dataSource, SqlMigrationRunner migrationRunner)
    {
        _dataSource = dataSource;
        _migrationRunner = migrationRunner;
    }

    public async Task EnsureSchemaAsync(CancellationToken cancellationToken = default)
    {
        await _migrationRunner.RunAsync(cancellationToken).ConfigureAwait(false);

        // The "vector" extension may not have existed yet when this data source's connections
        // first resolved the server's type catalog (e.g. on a brand-new database). Reload it so
        // the "vector" CLR<->PG type mapping registered by UseVector() actually resolves.
        await _dataSource.ReloadTypesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task EnsureEmbeddingModelAsync(EmbeddingModelInfo model, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO embedding_models (id, provider, model, dimensions, normalized)
            VALUES (@id, @provider, @model, @dimensions, @normalized)
            ON CONFLICT (id) DO NOTHING;
            """;
        command.Parameters.AddWithValue("id", model.Id);
        command.Parameters.AddWithValue("provider", model.Provider);
        command.Parameters.AddWithValue("model", model.Model);
        command.Parameters.AddWithValue("dimensions", model.Dimensions);
        command.Parameters.AddWithValue("normalized", model.Normalized);

        await ExecuteAsync(() => command.ExecuteNonQueryAsync(cancellationToken)).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<string, string>> GetExistingEmbeddingTextHashesAsync(
        IReadOnlyCollection<string> ids,
        string embeddingModelId,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        await using var connection = await OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, embedding_text_hash
            FROM code_documents
            WHERE embedding_model = @embedding_model AND id = ANY(@ids);
            """;
        command.Parameters.AddWithValue("embedding_model", embeddingModelId);
        command.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = ids.ToArray() });

        var result = new Dictionary<string, string>();
        await ExecuteAsync(async () =>
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                result[reader.GetString(0)] = reader.GetString(1);
            }

            return 0;
        }).ConfigureAwait(false);

        return result;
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
            await using var batch = new NpgsqlBatch(connection, transaction);
            foreach (var record in records)
            {
                batch.BatchCommands.Add(BuildUpsertCommand(record));
            }

            await ExecuteAsync(() => batch.ExecuteNonQueryAsync(cancellationToken)).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    private static NpgsqlBatchCommand BuildUpsertCommand(CodeDocumentRecord record)
    {
        var command = new NpgsqlBatchCommand(
            """
            INSERT INTO code_documents (
                id, embedding_model, schema_version, kind, language, project,
                namespace, type_name, member, source_file, source_hash, analyzed_at,
                embedding_text, embedding_text_hash, embedding, embedding_provider,
                embedding_dimensions, metadata, indexed_at
            ) VALUES (
                @id, @embedding_model, @schema_version, @kind, @language, @project,
                @namespace, @type_name, @member, @source_file, @source_hash, @analyzed_at,
                @embedding_text, @embedding_text_hash, @embedding, @embedding_provider,
                @embedding_dimensions, @metadata::jsonb, @indexed_at
            )
            ON CONFLICT (id, embedding_model) DO UPDATE SET
                schema_version = EXCLUDED.schema_version,
                kind = EXCLUDED.kind,
                language = EXCLUDED.language,
                project = EXCLUDED.project,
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
            """);

        command.Parameters.AddWithValue("id", record.Id);
        command.Parameters.AddWithValue("embedding_model", record.EmbeddingModelId);
        command.Parameters.AddWithValue("schema_version", (object?)record.SchemaVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("kind", record.Kind);
        command.Parameters.AddWithValue("language", (object?)record.Language ?? DBNull.Value);
        command.Parameters.AddWithValue("project", record.Project);
        command.Parameters.AddWithValue("namespace", (object?)record.Namespace ?? DBNull.Value);
        command.Parameters.AddWithValue("type_name", (object?)record.TypeName ?? DBNull.Value);
        command.Parameters.AddWithValue("member", (object?)record.Member ?? DBNull.Value);
        command.Parameters.AddWithValue("source_file", (object?)record.SourceFile ?? DBNull.Value);
        command.Parameters.AddWithValue("source_hash", (object?)record.SourceHash ?? DBNull.Value);
        command.Parameters.Add(new NpgsqlParameter("analyzed_at", NpgsqlDbType.TimestampTz)
        {
            Value = (object?)record.AnalyzedAt ?? DBNull.Value,
        });
        command.Parameters.AddWithValue("embedding_text", record.EmbeddingText);
        command.Parameters.AddWithValue("embedding_text_hash", record.EmbeddingTextHash);
        command.Parameters.AddWithValue("embedding", new Vector(record.Embedding));
        command.Parameters.AddWithValue("embedding_provider", record.EmbeddingProvider);
        command.Parameters.AddWithValue("embedding_dimensions", record.EmbeddingDimensions);
        command.Parameters.Add(new NpgsqlParameter("metadata", NpgsqlDbType.Jsonb) { Value = record.MetadataJson });
        command.Parameters.Add(new NpgsqlParameter("indexed_at", NpgsqlDbType.TimestampTz) { Value = record.IndexedAt });

        return command;
    }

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
