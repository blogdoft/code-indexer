# CodeSemanticIndexer

A production CLI that indexes `semantic-ir.jsonl` documents - produced by a separate static-analysis
tool - into PostgreSQL + [pgvector](https://github.com/pgvector/pgvector).

```text
semantic-ir.jsonl
        |
        v
CodeSemanticIndexer
        |
        +-- reads each JSONL document (streaming, never buffers the whole file)
        +-- takes embeddingText
        +-- generates an embedding
        +-- preserves the rest of the document as metadata
        +-- upserts into PostgreSQL
        v
PostgreSQL + pgvector
```

**This application does not:** parse or analyze C# source, use Roslyn, answer questions, do RAG,
call chat/completion LLMs, synthesize or rewrite `embeddingText`, or interpret the Semantic IR
schema beyond what it needs to route/store it. Its only job is embedding generation + persistence.

## Contents

- [Build](#build)
- [Tests](#tests)
- [Configuration](#configuration)
- [Running with OpenAI](#running-with-openai)
- [Running with an OpenAI-compatible endpoint](#running-with-an-openai-compatible-endpoint)
- [Running with Ollama](#running-with-ollama)
- [Running the Local provider](#running-the-local-provider)
- [PostgreSQL / pgvector](#postgresql--pgvector)
- [Architecture](#architecture)
- [Change detection](#change-detection)
- [Exit codes](#exit-codes)
- [Docker Compose (development)](#docker-compose-development)
- [Future RAG API](#future-rag-api)

## Build

```bash
dotnet restore
dotnet build
```

## Tests

Unit tests (no external dependencies - safe to run anywhere, anytime):

```bash
dotnet test --filter "Category!=Integration"
```

Integration tests (spin up a real PostgreSQL + pgvector container via
[Testcontainers](https://dotnet.testcontainers.org/) - require a working Docker daemon and network
access to pull `pgvector/pgvector:pg16` on first run):

```bash
dotnet test --filter "Category=Integration"
```

Run everything:

```bash
dotnet test
```

## Configuration

Standard .NET configuration: `appsettings.json` -> `appsettings.{Environment}.json` (optional,
select with `--environment`/`-e`, or `DOTNET_ENVIRONMENT`) -> environment variables (highest
precedence, `Section__Key` syntax, e.g. `Embeddings__ApiKey`).

```jsonc
{
  "ConnectionStrings": {
    "Database": "Host=localhost;Port=5432;Database=code_rag;Username=postgres;Password=postgres"
  },
  "Embeddings": {
    "Provider": "OpenAICompatible",   // OpenAI | OpenAICompatible | Ollama | Local
    "Model": "BAAI/bge-m3",
    "BaseUrl": "http://localhost:8080/v1",
    "ApiKey": null,                   // OpenAI: falls back to OPENAI_API_KEY
    "LocalModelPath": null,           // Local provider only
    "Dimensions": 1024,               // recommended: fixes the embedding_model id up front
    "Normalize": true,
    "BatchSize": 32,                  // texts per embedding API/inference call
    "TimeoutSeconds": 60,
    "MaxRetries": 3
  },
  "Indexing": {
    "BatchSize": 32,                  // documents read + upserted per DB transaction
    "SkipEmptyEmbeddingText": true,
    "SkipUnchanged": true,
    "ContinueOnError": false,
    "StripEmbeddingTextFromMetadata": true
  }
}
```

Never commit real secrets. `appsettings.json` in this repo ships with local-dev-only values (a
local `OpenAICompatible` endpoint, a `postgres`/`postgres` dev database). `appsettings.Example.json`
shows the OpenAI provider shape - copy what you need, it is not loaded automatically.

### CLI

```text
CodeSemanticIndexer <input.jsonl> [--project NAME] [--git-remote | --no-git-remote] [--verbose] [--environment NAME]
CodeSemanticIndexer list-projects [--verbose] [--environment NAME]
CodeSemanticIndexer migrate [--verbose] [--environment NAME]
CodeSemanticIndexer --help
```

```bash
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl --project MyApp
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl --git-remote
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl --verbose
dotnet run --project src/CodeSemanticIndexer -- list-projects
dotnet run --project src/CodeSemanticIndexer -- migrate
```

`migrate` applies any pending schema migrations and exits - it does not read or index anything. Use
it to prepare the database ahead of time (e.g. in a deploy step, with different DB permissions than
the indexing run itself) instead of relying on the automatic migration-on-every-run behavior.

#### Projects

Every document indexed in one run belongs to exactly one project. Resolution order:

1. `--project`/`-p NAME` on the command line, if given.
2. Otherwise, when running interactively, you are prompted for a name; typing one uses it.
3. Otherwise (prompt left blank, or stdin is not a terminal - e.g. CI) the project name is
   detected from the input file's own location: the name of the nearest ancestor directory
   containing a `.git` entry (the git repository's folder name), or the input file's containing
   folder name if no git repository is found.

The resolved name is upserted into the `projects` table (see [PostgreSQL / pgvector](#postgresql--pgvector)),
and every `code_documents` row from that run references it via `project_id`. `CodeSemanticIndexer
list-projects` lists every project currently stored.

#### Linking a project to its git repository

`projects.git_url`/`projects.git_raw_url` optionally store a branch-scoped base URL - a web UI
"blob" URL and a raw-content URL, respectively - meant to be concatenated with a
`code_documents.source_file` path by a downstream consumer to link straight to the source. This CLI
only populates them; it never does that concatenation itself.

When the input file lives inside a git repository with an `origin` remote and a resolvable current
branch:

1. `--git-remote` registers it without asking; `--no-git-remote` never registers it, also without
   asking. Passing both is an error.
2. Otherwise, when running interactively, you are asked to confirm; for a host this CLI doesn't
   recognize (anything but `github.com`/`gitlab.com`) you are also asked to pick a URL shape -
   GitHub-, GitLab-, or Forgejo/Gitea-style.
3. Otherwise (running non-interactively, e.g. CI) nothing is registered - unlike project name
   detection, this is opt-in only, since it writes a public-looking URL into the database.

An unresolvable step (no remote, detached HEAD, unrecognized host left unanswered) is never an
error - it's only ever a skip, and re-running `EnsureProjectAsync` without new URLs never clears
ones already stored.

## Running with OpenAI

```bash
export OPENAI_API_KEY="sk-..."
```

```json
{
  "Embeddings": { "Provider": "OpenAI", "Model": "text-embedding-3-small", "Dimensions": 1536 }
}
```

```bash
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl
```

Only `POST /v1/embeddings` is ever called - never chat/completion - and only `embeddingText` is
sent, never the full JSON document.

## Running with an OpenAI-compatible endpoint

Any server implementing `POST {BaseUrl}/embeddings` in the OpenAI wire format works: Text
Embeddings Inference, vLLM, Infinity, LM Studio, llama.cpp server, etc. `localhost` is not assumed
to mean any particular product.

```json
{
  "Embeddings": {
    "Provider": "OpenAICompatible",
    "BaseUrl": "http://localhost:8080/v1",
    "Model": "BAAI/bge-m3",
    "Dimensions": 1024
  }
}
```

`ApiKey` is optional for this provider (many local deployments don't authenticate).

## Running with Ollama

[Ollama](https://ollama.com/) is handled by its own provider module
(`CodeSemanticIndexer.Embeddings.Ollama`), speaking Ollama's native `POST {BaseUrl}/api/embed`
wire format directly - rather than routing through the `OpenAICompatible` provider's OpenAI wire
format. `BaseUrl` should point at the Ollama server root (no `/v1` suffix). Pull the model once,
then point the indexer at it:

```bash
ollama pull bge-m3
```

```json
{
  "Embeddings": {
    "Provider": "Ollama",
    "BaseUrl": "http://localhost:11434",
    "Model": "bge-m3",
    "Dimensions": 1024,
    "Normalize": true
  }
}
```

```bash
dotnet run --project src/CodeSemanticIndexer -- ./semantic-ir.jsonl
```

`ApiKey` is not used by this provider - Ollama doesn't authenticate by default. This is also the
recommended way to run BGE-M3 locally: Ollama runs the real BGE-M3 pipeline (SentencePiece
tokenizer, dense pooling) server-side, which is exactly what the `Local` provider in this CLI
cannot do in-process - see [Running the Local provider](#running-the-local-provider) for why.

## Running the Local provider

The `Local` provider runs a model **in-process**, fully offline, via
[ONNX Runtime](https://onnxruntime.ai/) + `Microsoft.ML.Tokenizers`.

**Supported:** single-vector, dense-output **BERT-family** encoders exported to ONNX with a
WordPiece tokenizer - e.g. `sentence-transformers/all-MiniLM-L6-v2`, `BAAI/bge-small-en-v1.5`,
`BAAI/bge-base-en-v1.5`, `intfloat/e5-base-v2`. Mean pooling over the attention mask, then optional
L2 normalization, produces the final vector - the standard sentence-embedding recipe for this model
family.

**Not supported: `BAAI/bge-m3`.** BGE-M3 uses an XLM-RoBERTa backbone with a **SentencePiece**
tokenizer (not WordPiece) and produces dense + sparse + multi-vector (ColBERT-style) outputs
simultaneously. `Microsoft.ML.Tokenizers.BertTokenizer` cannot tokenize its vocabulary, and there is
no first-party .NET SentencePiece tokenizer that matches it either - faking this by pooling the raw
ONNX export's last hidden state would silently produce a vector that does **not** match the output
of the official BGE-M3 pipeline, which is worse than not supporting it at all. **To run BGE-M3
locally, host it behind an OpenAI-compatible embeddings server** (Text Embeddings Inference,
Infinity, ...) and use the `OpenAICompatible` provider instead (see above, and the optional
`embeddings` profile in `docker-compose.yml`).

Configuration:

```json
{
  "Embeddings": {
    "Provider": "Local",
    "Model": "all-MiniLM-L6-v2",
    "LocalModelPath": "./models/all-MiniLM-L6-v2",
    "Dimensions": 384,
    "Normalize": true
  }
}
```

`LocalModelPath` must be a directory containing:

- `model.onnx` - a BERT-family ONNX export exposing `input_ids` and `attention_mask` inputs
  (`token_type_ids` is used when the model exposes it) and a `last_hidden_state` (or first) output.
- `vocab.txt` - the model's WordPiece vocabulary.

Export such a model with 🤗 Optimum, e.g.:

```bash
pip install optimum[exporters]
optimum-cli export onnx --model sentence-transformers/all-MiniLM-L6-v2 ./models/all-MiniLM-L6-v2
# vocab.txt ships in the model repo alongside tokenizer.json - copy it next to model.onnx
```

Runtime notes: CPU-only in this build (no CUDA/DirectML execution provider wired up); inference is
synchronous native code executed inline, so very large batches block the calling thread for the
duration of the call - keep `Embeddings:BatchSize` modest (the default 32 is a reasonable start) for
interactive use. `Dimensions`, if set, is validated against the model's actual hidden size on the
first embedding generated and mismatches always fail loudly (see [Validation](#exit-codes)).

## PostgreSQL / pgvector

Requires the [`vector`](https://github.com/pgvector/pgvector) extension, **version 0.7.0+** (needed
for an unconstrained `vector` column - see below). The connection string comes exclusively from
`ConnectionStrings:Database` (`configuration.GetConnectionString("Database")`) - never hardcoded.

Schema is applied automatically on every run via [FluentMigrator](https://fluentmigrator.github.io/)
migrations in `src/CodeSemanticIndexer/Migrations/Migrations/` (C# classes, identified by a
`yyyyMMddHHmmss` timestamp), tracked in FluentMigrator's own `VersionInfo` table - no manual setup
required beyond having a reachable, empty PostgreSQL database. All SQL at runtime (migrations
aside) goes through [Dapper](https://github.com/DapperLib/Dapper) - no hand-rolled ADO.NET.

Every primary and foreign key is numeric (`bigint identity`) - `code_documents.document_id` (the id
assigned by the upstream static-analysis tool) is a business/natural identifier, not a key; it is
only enforced unique together with `embedding_model_id`.

```sql
-- projects: one row per codebase this CLI has ever indexed into. The name is resolved once per
-- run (see "Projects" above) - not read per document - since one semantic-ir.jsonl always
-- describes one codebase.
CREATE TABLE projects (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text UNIQUE, created_at timestamptz
);

-- embedding_models: one row per (provider, model, dimensions) combination ever indexed with.
-- code_documents.embedding_model_id is a numeric foreign key into it - this is what stops vectors
-- from two different embedding spaces from ever being compared against each other.
CREATE TABLE embedding_models (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    provider text, model text, dimensions integer, normalized boolean,
    configuration jsonb, created_at timestamptz,
    UNIQUE (provider, model, dimensions)
);

CREATE TABLE code_documents (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    document_id text, embedding_model_id bigint REFERENCES embedding_models (id),
    project_id bigint REFERENCES projects (id),
    schema_version text, kind text, language text,
    namespace text, type_name text, member text,
    source_file text, source_hash text, analyzed_at timestamptz,
    embedding_text text, embedding_text_hash text,
    embedding vector,                 -- unconstrained: see "Why an unconstrained vector column"
    embedding_provider text, embedding_dimensions integer,
    metadata jsonb, indexed_at timestamptz,
    UNIQUE (document_id, embedding_model_id)
);
```

### Why an unconstrained `vector` column

Different providers/models produce different dimensionalities, and this table intentionally
supports more than one embedding model at a time (e.g. while migrating from one model to another).
A fixed `vector(N)` column would make that impossible. `code_documents.embedding_model_id` (backed
by `embedding_models`) is the mechanism that keeps vectors from different spaces from ever being
compared - **never mix vectors from two different models/providers/dimensions.**

### pgvector indexing strategy

Because the table can hold multiple dimensionalities at once, no single ANN index (HNSW/IVFFlat) is
created in the schema migration - pgvector's ANN indexes require one fixed dimensionality, and
building one against a genuinely multi-model table would be either wrong or would silently exclude
rows. Instead, `CodeDocumentRepository.EnsureEmbeddingModelAsync` creates one partial HNSW index per
`embedding_models` row automatically, the first time that model is registered (an `xmax = 0` check
on the `INSERT ... ON CONFLICT` distinguishes a genuinely new row from one already present, so the
index is only built once per model).

`embedding` itself has no declared dimension (it's an unconstrained `vector` column - see above), and
pgvector's HNSW/IVFFlat indexes need one at index-build time, so a plain
`USING hnsw (embedding vector_cosine_ops)` fails with `ERROR: column does not have dimensions`. This
is fixed by indexing an **expression** that casts to the fixed size of that one model, instead of the
bare column, scoped with a partial `WHERE`:

```sql
CREATE INDEX IF NOT EXISTS ix_code_documents_embedding_hnsw_3
    ON code_documents USING hnsw ((embedding::vector(1024)) vector_cosine_ops)
    WHERE embedding_model_id = 3;
```

(`1024` is that model's `dimensions`, `3` its `embedding_models.id` - see that table.) Because this
is an *expression* index, a query only uses it when its `ORDER BY`/`WHERE` reference the identical
expression - `embedding::vector(1024) <=> '[...]'::vector(1024)`, not the bare `embedding` column -
alongside the same `embedding_model_id` filter used above.

If a model was registered before this behavior existed, `EnsureEmbeddingModelAsync` won't build an
index for it retroactively - the row already exists, so the insert-only check never fires. Run the
`CREATE INDEX IF NOT EXISTS` statement above by hand once, with that model's id and dimensions.

Cosine distance (`vector_cosine_ops` / the `<=>` operator) is used throughout, matching how most
current embedding models are meant to be compared; adjust only if a specific model's documentation
recommends otherwise.

### Diagnostic query

This CLI does not implement retrieval - that's the future RAG API's job - but the same query it
will run can be used to sanity-check that an index looks right after indexing:

```sql
SELECT document_id, embedding_text, metadata,
       1 - (embedding <=> '[...]'::vector) AS similarity
FROM code_documents
WHERE embedding_model_id = <embedding_models.id>
ORDER BY embedding <=> '[...]'::vector
LIMIT 10;
```

This scans without needing an index. If you created the expression index above, use its exact
expression (`embedding::vector(1024) <=> '[...]'::vector(1024)`) in both the `SELECT` and
`ORDER BY` instead, so the planner actually picks it up.

## Architecture

```text
semantic-ir.jsonl
        v
JsonlSemanticDocumentReader   (Input/)      streaming IAsyncEnumerable<...>, one line at a time
        v
SemanticIndexer               (Indexing/)   batches, change detection, orchestration only
        v
IEmbeddingGenerator            (Embeddings.*) OpenAI | OpenAICompatible | Ollama | Local, one interface
        v
ICodeDocumentRepository        (Persistence/) Dapper + pgvector, batched-transaction upserts
```

Each embedding provider is its own class library, behind the single `IEmbeddingGenerator`
interface (in `CodeSemanticIndexer.Embeddings.Abstractions`) so the rest of the app never depends
on a concrete provider:

- `CodeSemanticIndexer.Embeddings.Abstractions` - `IEmbeddingGenerator`, `EmbeddingOptions`,
  `IEmbeddingProviderFactory` (the seam every provider module plugs into), shared HTTP retry policy.
- `CodeSemanticIndexer.Embeddings.OpenAI` - the OpenAI API and any generic OpenAI-compatible HTTP
  server (text-embeddings-inference, vLLM, LM Studio, ...), sharing one retry/parsing base class.
- `CodeSemanticIndexer.Embeddings.Ollama` - a native Ollama client (`POST /api/embed`), independent
  of the OpenAI wire format.
- `CodeSemanticIndexer.Embeddings.Local` - in-process ONNX Runtime inference, fully offline.

Which one runs is decided at startup by `EmbeddingGeneratorResolver`
(`src/CodeSemanticIndexer/Embeddings/`), matching `Embeddings:Provider` against every registered
`IEmbeddingProviderFactory` - adding a provider module never requires changing the resolver.

Responsibilities inside the main `CodeSemanticIndexer` project are kept separate on purpose:

- `Cli/` - argument/command parsing (`list-projects` vs. indexing) and project name resolution
  (`ProjectNameResolver`: explicit `--project`, interactive prompt, or git/folder detection).
- `Configuration/` - strongly-typed `IndexingOptions` (embedding options live in `Embeddings.Abstractions`).
- `Input/` - JSONL streaming + minimal document envelope (`SemanticDocument`). Tolerant of schema
  evolution: only `id`/`kind` are hard-required; everything else, including document kinds not yet
  invented, rides along in `RawDocument` (the original parsed JSON) rather than being hand-modeled
  field by field. The project every document belongs to is not read per line - it is resolved once
  per run (see "Projects" above).
- `Persistence/` - all SQL lives here, via [Dapper](https://github.com/DapperLib/Dapper). No ORM.
  `ProjectRepository` owns the `projects` table; `CodeDocumentRepository` owns `code_documents` and
  `embedding_models`.
- `Migrations/` - [FluentMigrator](https://fluentmigrator.github.io/) migration classes plus a thin
  `DatabaseMigrator` wrapper; FluentMigrator itself tracks what has been applied.
- `Indexing/` - `SemanticIndexer` is pure orchestration: it sequences the pieces above and applies
  the skip-empty / skip-unchanged / batch-size policies; it contains no I/O logic of its own.
- `Program.cs` - composition root: builds a `Microsoft.Extensions.DependencyInjection` container
  (registering every provider module, the repository, migrations), then CLI/console glue (wiring,
  the run header/summary, exit-code mapping). No business logic.

## Change detection

Before generating an embedding for a document, the indexer checks whether a row already exists for
`(document_id, embedding_model_id)` that is unchanged; if so, the document is skipped entirely - no
embedding call, no database write. This is what makes re-running the same (or a mostly-unchanged)
`semantic-ir.jsonl` file cheap and idempotent (`Indexing:SkipUnchanged`, default `true`).

"Unchanged" is decided two ways, in order:

1. **`source_hash`** - the upstream static-analysis tool's hash of the source file a document was
   extracted from (`code_documents.source_hash`). When both the incoming document and the stored row
   have one, this is the only signal compared: matching source hashes mean the document is skipped,
   differing ones mean it is re-embedded, regardless of what `embedding_text_hash` says. It's the
   cheaper and more direct check, and lets an edit elsewhere in the same file (which changes the
   file's hash) be distinguished from an edit to this specific document once compared alongside
   `embeddingText`.
2. **`embedding_text_hash`** - SHA-256 (hex) of `embeddingText`, stored on every row. Used as the
   fallback whenever either side has no source hash: documents from an analyzer that doesn't report
   one, or rows written before `source_hash` was populated.

`embedding_model_id` only becomes known immediately if `Embeddings:Dimensions` is configured -
setting it (as all the examples above do) is recommended, since it lets change detection kick in
from the very first batch. If left `null`, the first batch's documents are always embedded (to
observe the model's actual dimensionality), and every batch after that benefits from change
detection.

Dimension mismatches are never silently handled: if a provider/model ever returns a different
dimensionality than expected, the run fails immediately with a clear error - vectors are never
truncated, padded, or coerced.

## Exit codes

| Code | Meaning |
|-----:|---------|
| 0 | Success |
| 1 | Completed, but with one or more document-level failures (`ContinueOnError: true`) - or an unhandled error |
| 2 | Invalid command line |
| 3 | Input file not found |
| 4 | Invalid input file (bad JSON / missing required fields), and `ContinueOnError: false` |
| 5 | Configuration error |
| 6 | Embedding provider error (unreachable, rejected the request, retries exhausted) |
| 7 | Embedding dimension mismatch |
| 8 | PostgreSQL/pgvector unavailable or a write failed |
| 130 | Cancelled (Ctrl+C) |

## Docker Compose (development)

```bash
docker compose up -d          # PostgreSQL + pgvector on localhost:5432
docker compose down           # add -v to also drop the data volume
```

An optional local embeddings server (Text Embeddings Inference, CPU image) is available behind a
profile, for exercising the `OpenAICompatible` provider without any cloud dependency:

```bash
docker compose --profile embeddings up -d   # serves BAAI/bge-m3 on localhost:8080
```

An optional local Ollama server is available the same way, for exercising the native `Ollama`
provider:

```bash
docker compose --profile ollama up -d                                    # localhost:11434
docker exec code-semantic-indexer-ollama ollama pull bge-m3
```

## Future RAG API

**This application does not implement retrieval or RAG.** It only gets documents into pgvector. A
future, separate RAG API is expected to:

```text
question -> same embedding model (provider + model + dimensions + normalization) ->
query embedding -> pgvector similarity search (WHERE embedding_model = '...') ->
matching semantic documents (embedding_text + metadata) -> LLM
```

The `embedding_models` table plus the `embedding_model` foreign key on every row are exactly what
let that future API guarantee it's comparing apples to apples - by construction, this indexer never
lets vectors from two different providers/models/dimensions end up in the same comparison.
