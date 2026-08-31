using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Indexing;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Persistence;
using CodeSemanticIndexer.Tests.Embeddings;
using CodeSemanticIndexer.Tests.TestData;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace CodeSemanticIndexer.Tests.Indexing;

public class SemanticIndexerTests
{
    private readonly FakeEmbeddingGenerator _generator = new() { Dimensions = 4 };
    private readonly ICodeDocumentRepository _repository = Substitute.For<ICodeDocumentRepository>();
    private readonly JsonlSemanticDocumentReader _reader = new(NullLogger<JsonlSemanticDocumentReader>.Instance);

    public SemanticIndexerTests()
    {
        _repository
            .GetExistingDocumentHashesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ExistingDocumentHash>());
    }

    private const long TestProjectId = 1;

    private SemanticIndexer CreateIndexer(IndexingOptions? indexingOptions = null, EmbeddingOptions? embeddingOptions = null) =>
        new(
            _reader,
            _generator,
            _repository,
            TestProjectId,
            embeddingOptions ?? new EmbeddingOptions { Provider = "Fake", Model = "fake-model", Dimensions = 4 },
            indexingOptions ?? new IndexingOptions { BatchSize = 10 },
            NullLogger<SemanticIndexer>.Instance);

    [Fact]
    public async Task Should_GenerateEmbeddingsAndUpsert_When_DocumentsAreNew()
    {
        using var file = new TempFile(string.Join('\n', [SampleDocuments.TypeDocument, SampleDocuments.MethodDocument]));

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsRead.ShouldBe(2);
        result.EmbeddingsGenerated.ShouldBe(2);
        result.DocumentsIndexed.ShouldBe(2);
        result.Failures.ShouldBe(0);
        await _repository.Received(1).UpsertBatchAsync(
            Arg.Is<IReadOnlyCollection<CodeDocumentRecord>>(r => r.Count == 2), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_SkipDocument_When_EmbeddingTextIsEmptyAndSkipIsEnabled()
    {
        using var file = new TempFile(SampleDocuments.MethodDocumentEmptyEmbeddingText);
        var options = new IndexingOptions { BatchSize = 10, SkipEmptyEmbeddingText = true };

        var result = await CreateIndexer(options).RunAsync(file.Path);

        result.DocumentsSkippedEmpty.ShouldBe(1);
        result.EmbeddingsGenerated.ShouldBe(0);
        _generator.CallCount.ShouldBe(0);
    }

    [Fact]
    public async Task Should_CountFailure_When_EmbeddingTextEmptyAndSkipDisabledAndContinueOnError()
    {
        using var file = new TempFile(SampleDocuments.MethodDocumentEmptyEmbeddingText);
        var options = new IndexingOptions { BatchSize = 10, SkipEmptyEmbeddingText = false, ContinueOnError = true };

        var result = await CreateIndexer(options).RunAsync(file.Path);

        result.Failures.ShouldBe(1);
        result.DocumentsSkippedEmpty.ShouldBe(0);
    }

    [Fact]
    public async Task Should_Throw_When_EmbeddingTextEmptyAndSkipDisabledAndContinueOnErrorFalse()
    {
        using var file = new TempFile(SampleDocuments.MethodDocumentEmptyEmbeddingText);
        var options = new IndexingOptions { BatchSize = 10, SkipEmptyEmbeddingText = false, ContinueOnError = false };

        await Should.ThrowAsync<InvalidInputFileException>(() => CreateIndexer(options).RunAsync(file.Path));
    }

    [Fact]
    public async Task Should_SkipUnchangedDocument_When_StoredHashMatchesComputedHash()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        var existingHash = EmbeddingTextHasher.Hash("Entity kind: type.\n\nType: MyApp.Services.OrderService");
        _repository
            .GetExistingDocumentHashesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ExistingDocumentHash>
            {
                ["T:MyApp.Services.OrderService"] = new ExistingDocumentHash(existingHash, sourceHash: null),
            });

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsUnchanged.ShouldBe(1);
        result.EmbeddingsGenerated.ShouldBe(0);
        _generator.CallCount.ShouldBe(0);
        await _repository.DidNotReceive().UpsertBatchAsync(Arg.Any<IReadOnlyCollection<CodeDocumentRecord>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ReEmbedDocument_When_StoredHashDiffersFromComputedHash()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        _repository
            .GetExistingDocumentHashesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ExistingDocumentHash>
            {
                ["T:MyApp.Services.OrderService"] = new ExistingDocumentHash("stale-hash", sourceHash: null),
            });

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsUnchanged.ShouldBe(0);
        result.EmbeddingsGenerated.ShouldBe(1);
    }

    [Fact]
    public async Task Should_SkipUnchangedDocument_When_StoredSourceHashMatchesEvenIfTextHashDiffers()
    {
        // SampleDocuments.TypeDocument's sourceHash is "abc123". A stale/mismatched
        // embedding_text_hash is stored alongside it to prove source hash wins the comparison.
        using var file = new TempFile(SampleDocuments.TypeDocument);
        _repository
            .GetExistingDocumentHashesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ExistingDocumentHash>
            {
                ["T:MyApp.Services.OrderService"] = new ExistingDocumentHash("stale-hash", sourceHash: "abc123"),
            });

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsUnchanged.ShouldBe(1);
        result.EmbeddingsGenerated.ShouldBe(0);
        await _repository.DidNotReceive().UpsertBatchAsync(Arg.Any<IReadOnlyCollection<CodeDocumentRecord>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ReEmbedDocument_When_StoredSourceHashDiffersFromDocumentSourceHash()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        var matchingTextHash = EmbeddingTextHasher.Hash("Entity kind: type.\n\nType: MyApp.Services.OrderService");
        _repository
            .GetExistingDocumentHashesAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, ExistingDocumentHash>
            {
                ["T:MyApp.Services.OrderService"] = new ExistingDocumentHash(matchingTextHash, sourceHash: "old-source-hash"),
            });

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsUnchanged.ShouldBe(0);
        result.EmbeddingsGenerated.ShouldBe(1);
    }

    [Fact]
    public async Task Should_NotQueryForUnchangedDocuments_When_SkipUnchangedIsDisabled()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        var options = new IndexingOptions { BatchSize = 10, SkipUnchanged = false };

        await CreateIndexer(options).RunAsync(file.Path);

        await _repository.DidNotReceive().GetExistingDocumentHashesAsync(
            Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_PreserveMetadataAndStripEmbeddingText_When_UpsertingRecords()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        CodeDocumentRecord? captured = null;
        await _repository.UpsertBatchAsync(
            Arg.Do<IReadOnlyCollection<CodeDocumentRecord>>(records => captured = records.Single()),
            Arg.Any<CancellationToken>());

        await CreateIndexer().RunAsync(file.Path);

        captured.ShouldNotBeNull();
        captured!.documentId.ShouldBe("T:MyApp.Services.OrderService");
        captured.kind.ShouldBe("type");
        captured.projectId.ShouldBe(TestProjectId);
        captured.typeName.ShouldBe("MyApp.Services.OrderService");
        captured.metadataJson.ShouldNotContain("embeddingText");
        captured.metadataJson.ShouldContain("typeKind");
        captured.embeddingTextHash.ShouldBe(EmbeddingTextHasher.Hash(captured.embeddingText));
    }

    [Fact]
    public async Task Should_KeepEmbeddingTextInMetadata_When_StripEmbeddingTextFromMetadataIsFalse()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        var options = new IndexingOptions { BatchSize = 10, StripEmbeddingTextFromMetadata = false };
        CodeDocumentRecord? captured = null;
        await _repository.UpsertBatchAsync(
            Arg.Do<IReadOnlyCollection<CodeDocumentRecord>>(records => captured = records.Single()),
            Arg.Any<CancellationToken>());

        await CreateIndexer(options).RunAsync(file.Path);

        captured!.metadataJson.ShouldContain("embeddingText");
    }

    [Fact]
    public async Task Should_ChunkGeneratorCalls_When_MoreCandidatesThanEmbeddingsBatchSize()
    {
        var lines = Enumerable.Range(0, 5).Select(i =>
            $$"""{"id":"T:X{{i}}","kind":"type","project":"P","name":"X{{i}}","fullName":"X{{i}}","typeKind":"class","namespace":"NS","embeddingText":"text {{i}}"}""");
        using var file = new TempFile(string.Join('\n', lines));
        var embeddingOptions = new EmbeddingOptions { Provider = "Fake", Model = "fake-model", Dimensions = 4, BatchSize = 2 };

        var result = await CreateIndexer(embeddingOptions: embeddingOptions).RunAsync(file.Path);

        result.EmbeddingsGenerated.ShouldBe(5);
        _generator.CallCount.ShouldBe(3); // 2 + 2 + 1
        _generator.Calls.Select(c => c.Count).ShouldBe([2, 2, 1]);
    }

    [Fact]
    public async Task Should_RegisterEmbeddingModelFromObservedDimensions_When_DimensionsNotConfigured()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        var embeddingOptions = new EmbeddingOptions { Provider = "Fake", Model = "fake-model", Dimensions = null };

        var result = await CreateIndexer(embeddingOptions: embeddingOptions).RunAsync(file.Path);

        result.EmbeddingDimensions.ShouldBe(4);
        await _repository.Received(1).EnsureEmbeddingModelAsync(
            Arg.Is<EmbeddingModelInfo>(m => m.dimensions == 4 && m.provider == "Fake" && m.model == "fake-model"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Should_ContinueOnError_When_ParseErrorOccursAndContinueOnErrorTrue()
    {
        using var file = new TempFile(string.Join('\n', ["not json", SampleDocuments.TypeDocument]));
        var options = new IndexingOptions { BatchSize = 10, ContinueOnError = true };

        var result = await CreateIndexer(options).RunAsync(file.Path);

        result.Failures.ShouldBe(1);
        result.DocumentsRead.ShouldBe(1);
        result.DocumentsIndexed.ShouldBe(1);
    }

    [Fact]
    public async Task Should_Throw_When_ParseErrorOccursAndContinueOnErrorFalse()
    {
        using var file = new TempFile("not json");

        await Should.ThrowAsync<InvalidInputFileException>(() => CreateIndexer().RunAsync(file.Path));
    }

    [Fact]
    public async Task Should_Throw_When_EmbeddingProviderIsUnavailableAndContinueOnErrorFalse()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        _generator.ThrowOnNextCall = new EmbeddingGenerationException("provider down", wasTransient: true);

        await Should.ThrowAsync<EmbeddingGenerationException>(() => CreateIndexer().RunAsync(file.Path));
    }

    [Fact]
    public async Task Should_CountFailureAndContinue_When_EmbeddingProviderIsUnavailableAndContinueOnErrorTrue()
    {
        using var file = new TempFile(string.Join('\n', [SampleDocuments.TypeDocument, SampleDocuments.MethodDocument]));
        var options = new IndexingOptions { BatchSize = 1, ContinueOnError = true };

        // Fails only the first embedding call (first batch of size 1), delegates to the real fake afterwards.
        var wrapper = new ThrowOnceThenDelegate(_generator);

        var result = await new SemanticIndexer(
                _reader,
                wrapper,
                _repository,
                TestProjectId,
                new EmbeddingOptions { Provider = "Fake", Model = "fake-model", Dimensions = 4 },
                options,
                NullLogger<SemanticIndexer>.Instance)
            .RunAsync(file.Path);

        result.Failures.ShouldBe(1);
        result.DocumentsIndexed.ShouldBe(1);
    }

    [Fact]
    public async Task Should_KeepLastOccurrence_When_BatchContainsDuplicateDocumentId()
    {
        var first = """{"id":"T:X","kind":"type","project":"P","name":"X","fullName":"X","typeKind":"class","namespace":"NS","embeddingText":"first text"}""";
        var second = """{"id":"T:X","kind":"type","project":"P","name":"X","fullName":"X","typeKind":"class","namespace":"NS","embeddingText":"second text"}""";
        using var file = new TempFile(string.Join('\n', [first, second]));
        CodeDocumentRecord? captured = null;
        await _repository.UpsertBatchAsync(
            Arg.Do<IReadOnlyCollection<CodeDocumentRecord>>(records => captured = records.Single()),
            Arg.Any<CancellationToken>());

        var result = await CreateIndexer().RunAsync(file.Path);

        result.DocumentsRead.ShouldBe(2);
        result.DocumentsDuplicate.ShouldBe(1);
        result.EmbeddingsGenerated.ShouldBe(1);
        captured.ShouldNotBeNull();
        captured!.embeddingText.ShouldBe("second text");
    }

    [Fact]
    public async Task Should_ThrowOperationCanceledException_When_CancellationRequestedBeforeStart()
    {
        using var file = new TempFile(SampleDocuments.TypeDocument);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => CreateIndexer().RunAsync(file.Path, cts.Token));
    }
}

/// <summary>Fails the first GenerateAsync call, then delegates to the wrapped fake for every call after.</summary>
internal sealed class ThrowOnceThenDelegate : IEmbeddingGenerator
{
    private readonly FakeEmbeddingGenerator _inner;
    private bool _thrown;

    public ThrowOnceThenDelegate(FakeEmbeddingGenerator inner) => _inner = inner;

    public string Provider => _inner.Provider;

    public string Model => _inner.Model;

    public Task<IReadOnlyList<EmbeddingResult>> GenerateAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        if (!_thrown)
        {
            _thrown = true;
            throw new EmbeddingGenerationException("transient failure", wasTransient: true);
        }

        return _inner.GenerateAsync(texts, cancellationToken);
    }
}
