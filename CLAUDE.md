# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A .NET 9 CLI that indexes `semantic-ir.jsonl` documents (produced by a separate, external static-analysis tool)
into PostgreSQL + pgvector: read each JSONL document -> take its `embeddingText` -> generate an embedding ->
upsert the document (embedding + the rest of the JSON as metadata) into Postgres. It does not parse/analyze
source code itself, does not use Roslyn, and does not implement retrieval/RAG or call chat/completion LLMs -
see the README for the full non-goals list and the planned separate RAG API.

## Commands

```bash
dotnet restore
dotnet build
```

Unit tests (no external dependencies):

```bash
dotnet test --filter "Category!=Integration"
```

Integration tests (spin up real PostgreSQL + pgvector via Testcontainers - require Docker):

```bash
dotnet test --filter "Category=Integration"
```

Run everything, or a single test/fixture:

```bash
dotnet test
dotnet test --filter "FullyQualifiedName~SemanticIndexerTests"
dotnet test --filter "FullyQualifiedName~SemanticIndexerTests.Should_KeepLastOccurrence_When_BatchContainsDuplicateDocumentId"
```

Run the CLI:

```bash
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl [--project NAME] [--verbose] [--environment NAME]
dotnet run --project src/CodeSemanticIndexer -- list-projects
```

Local Postgres + pgvector (and optional local embedding servers) via `docker-compose.yml`:

```bash
docker compose up -d                        # PostgreSQL + pgvector on localhost:5432
docker compose --profile embeddings up -d   # + TEI serving BAAI/bge-m3 on localhost:8080
docker compose --profile ollama up -d       # + Ollama on localhost:11434
```

Configuration is standard .NET layering: `appsettings.json` -> `appsettings.{Environment}.json` -> env vars
(`Section__Key`, highest precedence). Never put real secrets in `appsettings.json`; copy the shape from
`appsettings.Example.json` for the OpenAI provider instead.

## Architecture

```text
semantic-ir.jsonl
        v
JsonlSemanticDocumentReader   (Input/)        streaming IAsyncEnumerable<...>, one line at a time
        v
SemanticIndexer               (Indexing/)     batches, change detection, orchestration only
        v
IEmbeddingGenerator            (Embeddings.*) OpenAI | OpenAICompatible | Ollama | Local, one interface
        v
ICodeDocumentRepository        (Persistence/) Dapper + pgvector, batched-transaction upserts
```

Each embedding provider is its own class library behind `IEmbeddingGenerator`
(`CodeSemanticIndexer.Embeddings.Abstractions`), so the rest of the app never depends on a concrete provider:

- `CodeSemanticIndexer.Embeddings.Abstractions` - the interface, `EmbeddingOptions`, `IEmbeddingProviderFactory`
  (the seam every provider plugs into), shared HTTP retry policy.
- `CodeSemanticIndexer.Embeddings.OpenAI` - OpenAI and any OpenAI-compatible HTTP server (TEI, vLLM, LM Studio, ...).
- `CodeSemanticIndexer.Embeddings.Ollama` - native Ollama client (`POST /api/embed`), independent wire format.
- `CodeSemanticIndexer.Embeddings.Local` - in-process ONNX Runtime inference, fully offline (BERT-family
  WordPiece encoders only - BGE-M3's SentencePiece tokenizer is unsupported in-process; run it behind an
  OpenAI-compatible server instead, see README).

`EmbeddingGeneratorResolver` (`src/CodeSemanticIndexer/Embeddings/`) picks the provider at startup by matching
`Embeddings:Provider` against every registered `IEmbeddingProviderFactory` - adding a provider module never
requires touching the resolver.

Inside the main `CodeSemanticIndexer` project, responsibilities are kept deliberately separate:

- `Cli/` - argument/command parsing (`list-projects` vs. indexing), project name resolution
  (`ProjectNameResolver`: `--project` flag, interactive prompt, or git/folder-name detection), and
  linking a project to its git repository (`GitRepositoryDetector`/`GitRemoteUrlParser`/
  `GitHostUrlBuilder`: reads the `origin` remote + current branch off disk, then - via
  `--git-remote`/`--no-git-remote` or an interactive prompt - resolves `projects.git_url`/
  `git_raw_url` for GitHub, GitLab, or Forgejo/Gitea).
- `Input/` - JSONL streaming + the `SemanticDocument` envelope. Tolerant of schema evolution: only
  `id`/`kind` are hard-required, everything else rides along in `RawDocument` rather than being hand-modeled.
- `Indexing/` - `SemanticIndexer` is pure orchestration (batches, skip-empty/skip-unchanged/dedup-by-id
  policies); it contains no I/O logic of its own.
- `Persistence/` - all SQL, via Dapper (no ORM). `ProjectRepository` owns `projects`; `CodeDocumentRepository`
  owns `code_documents` and `embedding_models`.
- `Migrations/` - FluentMigrator migration classes (`yyyyMMddHHmmss`-named), applied automatically on every run.
- `Program.cs` - composition root (DI container, provider registration) plus CLI/console glue and exit-code
  mapping. No business logic.

### Data model invariants (see README for full schema + rationale)

- Every primary/foreign key is numeric (`bigint identity`); `code_documents.document_id` (the upstream tool's
  id) is a natural key, enforced unique only together with `embedding_model_id`.
- `embedding_models` holds one row per `(provider, model, dimensions)` combo ever indexed with; vectors from
  different providers/models/dimensions must never be compared against each other - `embedding_model_id` is
  the mechanism that prevents it.
- The `embedding` column is intentionally unconstrained (no fixed `vector(N)`) because the table supports
  multiple embedding models at once. Because of that, no single ANN index is created in migrations -
  `CodeDocumentRepository.EnsureEmbeddingModelAsync` creates one partial HNSW index per `embedding_models` row
  automatically, the first time that model is registered, indexing the cast expression
  `(embedding::vector(N))` scoped with `WHERE embedding_model_id = <id>`.
- Change detection (`Indexing:SkipUnchanged`, default true) prefers comparing `source_hash` (the upstream
  tool's file hash) when both sides have one, falling back to `embedding_text_hash` (SHA-256 of
  `embeddingText`) otherwise. Dimension mismatches between a provider's actual output and the configured/
  observed dimensions always fail loudly - never truncated, padded, or coerced.
- A batch is deduplicated by document `Id` before hashing/embedding (`SemanticIndexer.DeduplicateById`) -
  the last occurrence wins, counted in `IndexingResult.DocumentsDuplicate`.

Exit codes are meaningful and tested against (0 success, 2 invalid CLI, 3 input not found, 4 invalid input
file, 5 config error, 6 embedding provider error, 7 dimension mismatch, 8 database error, 130 cancelled) -
see the README's "Exit codes" table before changing `Program.cs` error handling.

## Commits

Always use semantic commit messages (Conventional Commits), e.g.:

- `feat: add X`
- `fix: correct Y`
- `refactor: simplify Z`
- `chore: update W`
- `test: add coverage for V`
- `docs: document U`

Format: `<type>(<optional scope>): <short summary>`, imperative mood, no period at the end of the summary line.
