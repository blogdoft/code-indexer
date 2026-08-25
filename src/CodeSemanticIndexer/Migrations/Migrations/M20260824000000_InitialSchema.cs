using FluentMigrator;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Creates the full schema from scratch: the pgvector extension, embedding_models, and
/// code_documents. Every primary and foreign key is numeric (bigint identity) - the only text
/// "key-shaped" column is code_documents.document_id, which is a business/natural identifier (the
/// id assigned by the upstream static-analysis tool), not a primary or foreign key; it is enforced
/// unique together with embedding_model_id and used as the ON CONFLICT target for upserts.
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

            .WithColumn("schema_version").AsString().Nullable()
            .WithColumn("kind").AsString().NotNullable()
            .WithColumn("language").AsString().Nullable()
            .WithColumn("project").AsString().NotNullable()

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

        Create.Index("ix_code_documents_project").OnTable("code_documents").OnColumn("project");
        Create.Index("ix_code_documents_kind").OnTable("code_documents").OnColumn("kind");
        Create.Index("ix_code_documents_embedding_model_id").OnTable("code_documents").OnColumn("embedding_model_id");

        // GIN index on jsonb has no FluentMigrator API - falls back to raw SQL like the vector
        // column above.
        Execute.Sql("CREATE INDEX ix_code_documents_metadata_gin ON code_documents USING gin (metadata);");

        // No ANN vector index (HNSW/IVFFlat) is created here on purpose: this table can hold
        // embeddings from multiple models/dimensions at once, and pgvector's ANN indexes require a
        // single fixed dimensionality at build time - "embedding" is deliberately unconstrained. Once
        // a deployment settles on one embedding_model for querying, create a partial index scoped to
        // it, indexing a cast expression instead of the bare column so pgvector has a fixed dimension
        // to work with, e.g. for a 1024-dimension model with embedding_model_id = 3:
        //
        //   CREATE INDEX ix_code_documents_embedding_hnsw
        //       ON code_documents USING hnsw ((embedding::vector(1024)) vector_cosine_ops)
        //       WHERE embedding_model_id = 3;
        //
        // See README.md "pgvector indexing strategy" for details.
    }

    public override void Down()
    {
        Delete.Table("code_documents");
        Delete.Table("embedding_models");
    }
}
