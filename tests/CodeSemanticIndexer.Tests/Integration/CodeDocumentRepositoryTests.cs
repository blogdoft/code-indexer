using CodeSemanticIndexer.Indexing;
using CodeSemanticIndexer.Migrations;
using CodeSemanticIndexer.Persistence;
using FluentMigrator.Runner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;

namespace CodeSemanticIndexer.Tests.Integration;

/// <summary>
/// Exercises the real schema (applied via FluentMigrator) against a disposable PostgreSQL +
/// pgvector container via Testcontainers. Separate from the unit tests (see README "Tests") -
/// requires a working Docker (or compatible) daemon and network access to pull the image on first
/// run.
/// </summary>
[Trait("Category", "Integration")]
public sealed class CodeDocumentRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    private NpgsqlDataSource _dataSource = null!;
    private ServiceProvider _migrationProvider = null!;
    private CodeDocumentRepository _repository = null!;
    private long _projectId;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var builder = new NpgsqlDataSourceBuilder(_container.GetConnectionString());
        builder.UseVector();
        _dataSource = builder.Build();

        var services = new ServiceCollection();
        services.AddFluentMigratorCore()
            .ConfigureRunner(rb => rb
                .AddPostgres()
                .WithGlobalConnectionString(_container.GetConnectionString())
                .ScanIn(typeof(InitialSchema).Assembly).For.Migrations())
            .AddLogging(lb => lb.AddFluentMigratorConsole());
        services.AddSingleton<DatabaseMigrator>();
        _migrationProvider = services.BuildServiceProvider();

        _repository = new CodeDocumentRepository(_dataSource, _migrationProvider.GetRequiredService<DatabaseMigrator>());
        await _repository.EnsureSchemaAsync();

        var projectRepository = new ProjectRepository(_dataSource, _migrationProvider.GetRequiredService<DatabaseMigrator>());
        _projectId = await projectRepository.EnsureProjectAsync("MyApp.Services");
    }

    public async Task DisposeAsync()
    {
        await _migrationProvider.DisposeAsync();
        await _dataSource.DisposeAsync();
        await _container.DisposeAsync();
    }

    private CodeDocumentRecord SampleRecord(string documentId, long embeddingModelId, float[] vector, string embeddingText = "hello world") =>
        new(
            DocumentId: documentId,
            EmbeddingModelId: embeddingModelId,
            SchemaVersion: "1.0",
            Kind: "type",
            Language: "csharp",
            ProjectId: _projectId,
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
    public async Task Should_GenerateNumericPrimaryKeys_When_TablesAreCreated()
    {
        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT table_name, column_name, data_type
            FROM information_schema.columns
            WHERE table_name IN ('embedding_models', 'code_documents') AND column_name IN ('id', 'embedding_model_id');
            """;

        var types = new Dictionary<string, string>();
        await using (var reader = await command.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                types[$"{reader.GetString(0)}.{reader.GetString(1)}"] = reader.GetString(2);
            }
        }

        types["embedding_models.id"].ShouldBe("bigint");
        types["code_documents.id"].ShouldBe("bigint");
        types["code_documents.embedding_model_id"].ShouldBe("bigint");
    }

    [Fact]
    public async Task Should_InsertAndReadBackVector_When_UpsertingNewDocument()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM code_documents WHERE document_id = 'T:X';";
        var count = (long)(await command.ExecuteScalarAsync())!;

        count.ShouldBe(1);
    }

    [Fact]
    public async Task Should_NotDuplicateRow_When_UpsertingSameDocumentTwice()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [0f, 1f, 0f, 0f], "updated text")]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*), max(embedding_text) FROM code_documents WHERE document_id = 'T:X';";
        await using var reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();

        reader.GetInt64(0).ShouldBe(1);
        reader.GetString(1).ShouldBe("updated text");
    }

    [Fact]
    public async Task Should_KeepBothVersions_When_SameIdUpsertedUnderDifferentEmbeddingModels()
    {
        var modelA = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "model-a", 4, true));
        var modelB = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "model-b", 4, true));

        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelA, [1f, 0f, 0f, 0f])]);
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelB, [0f, 1f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM code_documents WHERE document_id = 'T:X';";
        var count = (long)(await command.ExecuteScalarAsync())!;

        count.ShouldBe(2);
    }

    [Fact]
    public async Task Should_ReuseSameId_When_EnsureEmbeddingModelCalledTwiceWithSameNaturalKey()
    {
        var first = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));
        var second = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));

        second.ShouldBe(first);
    }

    [Fact]
    public async Task Should_PreserveJsonbMetadata_When_UpsertingDocument()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT metadata ->> 'kind' FROM code_documents WHERE document_id = 'T:X';";
        var kind = (string)(await command.ExecuteScalarAsync())!;

        kind.ShouldBe("type");
    }

    [Fact]
    public async Task Should_RankByCosineSimilarity_When_QueryingWithPgvectorDistanceOperator()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync(
        [
            SampleRecord("T:Close", modelId, [1f, 0f, 0f, 0f]),
            SampleRecord("T:Far", modelId, [-1f, 0f, 0f, 0f]),
        ]);

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT document_id
            FROM code_documents
            WHERE embedding_model_id = @model
            ORDER BY embedding <=> '[1,0,0,0]'
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("model", modelId);
        var closestId = (string)(await command.ExecuteScalarAsync())!;

        closestId.ShouldBe("T:Close");
    }

    [Fact]
    public async Task Should_CreateScopedHnswIndex_When_NewEmbeddingModelIsRegistered()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "hnsw-model", 4, true));

        await using var connection = await _dataSource.OpenConnectionAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT indexdef FROM pg_indexes WHERE tablename = 'code_documents' AND indexname = @name;";
        command.Parameters.AddWithValue("name", $"ix_code_documents_embedding_hnsw_{modelId}");
        var indexDef = (string?)await command.ExecuteScalarAsync();

        indexDef.ShouldNotBeNull();
        indexDef.ShouldContain("hnsw");
        indexDef.ShouldContain($"embedding_model_id = {modelId}");
    }

    [Fact]
    public async Task Should_NotFail_When_EnsureEmbeddingModelCalledTwiceAfterIndexAlreadyExists()
    {
        var first = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "hnsw-model-2", 4, true));
        var second = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "hnsw-model-2", 4, true));

        second.ShouldBe(first);
    }

    [Fact]
    public async Task Should_ReturnExistingHashes_When_DocumentsAlreadyIndexed()
    {
        var modelId = await _repository.EnsureEmbeddingModelAsync(new EmbeddingModelInfo("Fake", "test-model", 4, true));
        await _repository.UpsertBatchAsync([SampleRecord("T:X", modelId, [1f, 0f, 0f, 0f])]);

        var hashes = await _repository.GetExistingDocumentHashesAsync(["T:X", "T:Unknown"], modelId);

        hashes.ContainsKey("T:X").ShouldBeTrue();
        hashes.ContainsKey("T:Unknown").ShouldBeFalse();
        hashes["T:X"].EmbeddingTextHash.ShouldBe(EmbeddingTextHasher.Hash("hello world"));
        hashes["T:X"].SourceHash.ShouldBe("abc123");
    }
}
