using CodeSemanticIndexer.Indexing;
using CodeSemanticIndexer.Migrations;
using CodeSemanticIndexer.Persistence;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;

namespace CodeSemanticIndexer.Tests.Integration;

/// <summary>
/// Exercises the real schema against a disposable PostgreSQL + pgvector container via
/// Testcontainers. Separate from the unit tests (see README "Tests") - requires a working Docker
/// (or compatible) daemon and network access to pull the image on first run.
/// </summary>
[Trait("Category", "Integration")]
public sealed class PostgresCodeDocumentRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    private NpgsqlDataSource _dataSource = null!;
    private PostgresCodeDocumentRepository _repository = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var builder = new NpgsqlDataSourceBuilder(_container.GetConnectionString());
        builder.UseVector();
        _dataSource = builder.Build();

        var migrationRunner = new SqlMigrationRunner(_dataSource, NullLogger<SqlMigrationRunner>.Instance);
        _repository = new PostgresCodeDocumentRepository(_dataSource, migrationRunner);
        await _repository.EnsureSchemaAsync();
    }

    public async Task DisposeAsync()
    {
        await _dataSource.DisposeAsync();
        await _container.DisposeAsync();
    }

    private static CodeDocumentRecord SampleRecord(string id, string embeddingModelId, float[] vector, string embeddingText = "hello world") =>
        new(
            Id: id,
            EmbeddingModelId: embeddingModelId,
            SchemaVersion: "1.0",
            Kind: "type",
            Language: "csharp",
            Project: "MyApp.Services",
            Namespace: "MyApp.Services",
            TypeName: "MyApp.Services.OrderService",
            Member: null,
            SourceFile: "src/OrderService.cs",
            SourceHash: "abc123",
            AnalyzedAt: DateTimeOffset.Parse("2026-08-24T10:30:00Z"),
            EmbeddingText: embeddingText,
            EmbeddingTextHash: EmbeddingTextHasher.Hash(embeddingText),
            Embedding: vector,
            EmbeddingProvider: "Fake",
            EmbeddingDimensions: vector.Length,
            MetadataJson: """{"id":"T:X","kind":"type","project":"P"}""",
            IndexedAt: DateTimeOffset.UtcNow);

    [Fact]
    public async Task Should_CreateVectorExtensionAndTables_When_EnsureSchemaRuns()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT extname FROM pg_extension WHERE extname = 'vector';";
        var result = await command.ExecuteScalarAsync();

        result.ShouldBe("vector");
    }

    [Fact]
    public async Task Should_InsertAndReadBackVector_When_UpsertingNewDocument()
    {
        const string modelId = "fake:test-model:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelId, "Fake", "test-model", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM code_documents WHERE id = 'T:X';";
        var count = (long)(await command.ExecuteScalarAsync())!;

        count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_NotDuplicateRow_When_UpsertingSameDocumentTwice()
    {
        const string modelId = "fake:test-model:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelId, "Fake", "test-model", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [0f, 1f, 0f, 0f], "updated text")]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*), max(embedding_text) FROM code_documents WHERE id = 'T:X';";
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        reader.GetInt64(0).ShouldBe(1);
        reader.GetString(1).ShouldBe("updated text");
    }

    [Fact]
    public async Task Should_KeepBothVersions_When_SameIdUpsertedUnderDifferentEmbeddingModels()
    {
        const string modelA = "fake:model-a:4d";
        const string modelB = "fake:model-b:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelA, "Fake", "model-a", 4, true));
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelB, "Fake", "model-b", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelA, [1f, 0f, 0f, 0f])]);
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelB, [0f, 1f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM code_documents WHERE id = 'T:X';";
        var count = (long)(await command.ExecuteScalarAsync())!;

        count.ShouldBe(2);
    }

    [Fact]
    public async Task Should_PreserveJsonbMetadata_When_UpsertingDocument()
    {
        const string modelId = "fake:test-model:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelId, "Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT metadata ->> 'kind' FROM code_documents WHERE id = 'T:X';";
        var kind = (string)(await command.ExecuteScalarAsync())!;

        kind.ShouldBe("type");
    }

    [Fact]
    public async Task Should_RankByCosineSimilarity_When_QueryingWithPgvectorDistanceOperator()
    {
        const string modelId = "fake:test-model:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelId, "Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync(
        [
            SampleRecord("T:Close", modelId, [1f, 0f, 0f, 0f]),
            SampleRecord("T:Far", modelId, [-1f, 0f, 0f, 0f]),
        ]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id
            FROM code_documents
            WHERE embedding_model = @model
            ORDER BY embedding <=> '[1,0,0,0]'
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("model", modelId);
        var closestId = (string)(await command.ExecuteScalarAsync())!;

        closestId.ShouldBe("T:Close");
    }

    [Fact]
    public async Task Should_ReturnExistingHashes_When_DocumentsAlreadyIndexed()
    {
        const string modelId = "fake:test-model:4d";
        await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo(modelId, "Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        var hashes = await _repository.GetExistingEmbeddingTextHashesAsync(["T:X", "T:Unknown"], modelId);

        hashes.ContainsKey("T:X").ShouldBeTrue();
        hashes.ContainsKey("T:Unknown").ShouldBeFalse();
        hashes["T:X"].ShouldBe(EmbeddingTextHasher.Hash("hello world"));
    }
}
