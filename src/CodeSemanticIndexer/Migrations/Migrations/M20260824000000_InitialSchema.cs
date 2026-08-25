using FluentMigrator;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Creates the full schema from scratch: the pgvector extension, projects, embedding_models, and
/// code_documents. Every primary and foreign key is numeric (bigint identity) - the only text
/// "key-shaped" columns are code_documents.document_id (a business/natural identifier assigned by
/// the upstream static-analysis tool, not a primary or foreign key; enforced unique together with
/// embedding_model_id and used as the ON CONFLICT target for upserts) and projects.name (resolved
/// once per indexing run - typed in, or detected from the git repository/folder of the
/// semantic-ir.jsonl being indexed - enforced unique and used as the ON CONFLICT target when a run
/// reuses an existing project).
/// </summary>
[Migration(20260824000000)]
public sealed class InitialSchema : Migration
{
    public override void Up()
    {
        // Different embedding models produce different dimensionalities, and this table
        // intentionally supports more than one model at a time, so "embedding" is declared as an
        // unconstrained "vector" - FluentMigrator has no built-in column type for it.
        Execute.Sql("CREATE EXTENSION IF NOT EXISTS vector;");

        // One row per project a run has ever indexed into. A semantic-ir.jsonl file always
        // describes one codebase, so the project is resolved once per CLI run - not read per
        // document - and every code_documents row from that run points at the same project.
        Create.Table("projects")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("name").AsString().NotNullable()
            .WithColumn("created_at").AsCustom("timestamptz").NotNullable().WithDefault(SystemMethods.CurrentUTCDateTime);

        Create.UniqueConstraint("ux_projects_name").OnTable("projects").Columns("name");

        Create.Table("embedding_models")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("provider").AsString().NotNullable()
            .WithColumn("model").AsString().NotNullable()
            .WithColumn("dimensions").AsInt32().NotNullable()
            .WithColumn("normalized").AsBoolean().NotNullable()
            .WithColumn("configuration").AsCustom("jsonb").Nullable()
            .WithColumn("created_at").AsCustom("timestamptz").NotNullable().WithDefault(SystemMethods.CurrentUTCDateTime);

        Create.UniqueConstraint("ux_embedding_models_provider_model_dimensions")
            .OnTable("embedding_models")
            .Columns("provider", "model", "dimensions");

        Create.Table("code_documents")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("document_id").AsString().NotNullable()
            .WithColumn("embedding_model_id").AsInt64().NotNullable()
                .ForeignKey("embedding_models", "id")
            .WithColumn("project_id").AsInt64().NotNullable()
                .ForeignKey("projects", "id")

            .WithColumn("schema_version").AsString().Nullable()
            .WithColumn("kind").AsString().NotNullable()
            .WithColumn("language").AsString().Nullable()

            .WithColumn("namespace").AsString().Nullable()
            .WithColumn("type_name").AsString().Nullable()
            .WithColumn("member").AsString().Nullable()

            .WithColumn("source_file").AsString().Nullable()
            .WithColumn("source_hash").AsString().Nullable()
            .WithColumn("analyzed_at").AsCustom("timestamptz").Nullable()

            .WithColumn("embedding_text").AsString(int.MaxValue).NotNullable()
            .WithColumn("embedding_text_hash").AsString().NotNullable()
            .WithColumn("embedding").AsCustom("vector").NotNullable()
            .WithColumn("embedding_provider").AsString().NotNullable()
            .WithColumn("embedding_dimensions").AsInt32().NotNullable()

            .WithColumn("metadata").AsCustom("jsonb").NotNullable()
            .WithColumn("indexed_at").AsCustom("timestamptz").NotNullable();

        Create.UniqueConstraint("ux_code_documents_document_id_embedding_model")
            .OnTable("code_documents")
            .Columns("document_id", "embedding_model_id");

        Create.Index("ix_code_documents_project_id").OnTable("code_documents").OnColumn("project_id");
        Create.Index("ix_code_documents_kind").OnTable("code_documents").OnColumn("kind");
        Create.Index("ix_code_documents_embedding_model_id").OnTable("code_documents").OnColumn("embedding_model_id");

        // GIN index on jsonb has no FluentMigrator API - falls back to raw SQL like the vector
        // column above.
        Execute.Sql("CREATE INDEX ix_code_documents_metadata_gin ON code_documents USING gin (metadata);");

        // No ANN vector index (HNSW/IVFFlat) is created here on purpose: this table can hold
        // embeddings from multiple models/dimensions at once, and pgvector's ANN indexes require a
        // single fixed dimensionality at build time - "embedding" is deliberately unconstrained.
        // Instead, CodeDocumentRepository.EnsureEmbeddingModelAsync creates one partial HNSW index
        // per embedding_models row the first time it is inserted, indexing a cast expression scoped
        // to that model's id instead of the bare column, e.g. for a 1024-dimension model with
        // embedding_model_id = 3:
        //
        //   CREATE INDEX IF NOT EXISTS ix_code_documents_embedding_hnsw_3
        //       ON code_documents USING hnsw ((embedding::vector(1024)) vector_cosine_ops)
        //       WHERE embedding_model_id = 3;
        //
        // See README.md "pgvector indexing strategy" for details.
    }

    public override void Down()
    {
        Delete.Table("code_documents");
        Delete.Table("embedding_models");
        Delete.Table("projects");
    }
}
