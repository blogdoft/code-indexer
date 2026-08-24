-- Requires the pgvector extension (https://github.com/pgvector/pgvector), version 0.7.0 or
-- later so the "embedding" column can be declared as an unconstrained "vector" type: different
-- embedding models produce different dimensionalities, and this table intentionally supports more
-- than one model at a time (see embedding_models / embedding_model foreign key below).
CREATE EXTENSION IF NOT EXISTS vector;

-- One row per (provider, model, dimensions) combination this database has ever indexed with.
-- code_documents.embedding_model points here, which is what stops vectors from two different
-- embedding spaces from ever being compared against each other.
CREATE TABLE IF NOT EXISTS embedding_models
(
    id            text PRIMARY KEY,
    provider      text NOT NULL,
    model         text NOT NULL,
    dimensions    integer NOT NULL,
    normalized    boolean NOT NULL,
    configuration jsonb,
    created_at    timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS code_documents
(
    id                    text        NOT NULL,
    embedding_model       text        NOT NULL REFERENCES embedding_models (id),

    schema_version        text,
    kind                  text        NOT NULL,
    language              text,
    project               text        NOT NULL,

    namespace             text,
    type_name             text,
    member                text,

    source_file           text,
    source_hash           text,
    analyzed_at           timestamptz,

    embedding_text        text        NOT NULL,
    embedding_text_hash   text        NOT NULL,

    embedding             vector      NOT NULL,

    embedding_provider    text        NOT NULL,
    embedding_dimensions  integer     NOT NULL,

    metadata              jsonb       NOT NULL,

    indexed_at            timestamptz NOT NULL,

    PRIMARY KEY (id, embedding_model)
);

-- Supports the change-detection lookup (id + embedding_model -> embedding_text_hash) without a
-- sequential scan; it is also the primary key's index, listed here only for readability.
CREATE INDEX IF NOT EXISTS ix_code_documents_project ON code_documents (project);
CREATE INDEX IF NOT EXISTS ix_code_documents_kind ON code_documents (kind);
CREATE INDEX IF NOT EXISTS ix_code_documents_embedding_model ON code_documents (embedding_model);
CREATE INDEX IF NOT EXISTS ix_code_documents_metadata_gin ON code_documents USING gin (metadata);

-- No ANN vector index (HNSW/IVFFlat) is created here on purpose: this table can hold embeddings
-- from multiple models/dimensions at once, and pgvector's ANN indexes require a single fixed
-- dimensionality at build time - "embedding" is deliberately unconstrained (no declared
-- dimension), so indexing it directly fails with "ERROR: column does not have dimensions". Once a
-- deployment settles on one embedding_model for querying, create a partial index scoped to it,
-- indexing a cast expression instead of the bare column so pgvector has a fixed dimension to work
-- with. Real example, for bge-m3 (1024 dimensions) served through Ollama/OpenAICompatible:
--
--   CREATE INDEX ix_code_documents_embedding_hnsw
--       ON code_documents USING hnsw ((embedding::vector(1024)) vector_cosine_ops)
--       WHERE embedding_model = 'openaicompatible:bge-m3:1024d';
--
-- Replace 1024 and the embedding_model value with the ones for your own model (see the
-- embedding_models table). Any query that should use this index must reference the identical
-- expression - embedding::vector(1024) <=> '[...]'::vector(1024) - not the bare embedding column.
-- See README.md "pgvector indexing strategy" for details.
