using FluentMigrator;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Replaces "ix_code_query_feedback_project_id" (from M20260903120000_AddCodeQueryFeedback) with a
/// composite "ix_code_query_feedback_project_id_created_at" - the separate code-rag-api project's
/// new GET .../code-queries/feedback/stats endpoint (see its
/// .specs/code-query-feedback-stats.md) always filters "created_at" within a "project_id" group
/// (per project, per ISO week, over windows up to 366 days), and the "project_id" prefix alone
/// still serves the existing FeedbackRepository.ExistsForProjectAsync equality-only lookup.
/// </summary>
[Migration(20260903150000)]
public sealed class RenameCodeQueryFeedbackProjectIdIndex : Migration
{
    public override void Up()
    {
        Delete.Index("ix_code_query_feedback_project_id").OnTable("code_query_feedback");
        Create.Index("ix_code_query_feedback_project_id_created_at")
            .OnTable("code_query_feedback")
            .OnColumn("project_id").Ascending()
            .OnColumn("created_at").Ascending();
    }

    public override void Down()
    {
        Delete.Index("ix_code_query_feedback_project_id_created_at").OnTable("code_query_feedback");
        Create.Index("ix_code_query_feedback_project_id").OnTable("code_query_feedback").OnColumn("project_id");
    }
}
