using FluentMigrator;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Creates "code_query_feedback", written to by the separate code-rag-api project (POST
/// /api/v1/projects/{projectId}/code-queries/feedback - see its .specs/query-feedback.md) to record
/// whether a code-query's results were actually useful. This CLI owns schema changes for the shared
/// database, so the table is defined here even though nothing in this codebase reads or writes it.
/// "similarities" holds only the code-query response's "similarity" values (not "rerankScore"), one
/// per returned result, in an unconstrained-length float8[] - FluentMigrator has no fluent API for
/// Postgres arrays, so AsCustom carries the raw type like "embedding"/"jsonb" elsewhere. The API-facing
/// field is "user", but the column is "username" since "user" is a reserved/problematic identifier in
/// raw SQL.
/// </summary>
[Migration(20260903120000)]
public sealed class AddCodeQueryFeedback : Migration
{
    public override void Up()
    {
        Create.Table("code_query_feedback")
            .WithColumn("id").AsInt64().PrimaryKey().Identity()
            .WithColumn("project_id").AsInt64().NotNullable()
                .ForeignKey("projects", "id")
            .WithColumn("question").AsString(int.MaxValue).NotNullable()
            .WithColumn("useful").AsBoolean().NotNullable()
            .WithColumn("similarities").AsCustom("float8[]").NotNullable()
            .WithColumn("reason").AsString(int.MaxValue).Nullable()
            .WithColumn("username").AsString().NotNullable()
            .WithColumn("created_at").AsCustom("timestamptz").NotNullable().WithDefault(SystemMethods.CurrentUTCDateTime);

        Create.Index("ix_code_query_feedback_project_id").OnTable("code_query_feedback").OnColumn("project_id");
    }

    public override void Down()
    {
        Delete.Table("code_query_feedback");
    }
}
