using FluentMigrator;

namespace CodeSemanticIndexer.Migrations;

/// <summary>
/// Adds two optional base-URL columns to projects: "git_url" (a web UI base, e.g. a GitHub/Forgejo
/// "blob" URL for a branch) and "git_raw_url" (a raw-content base, e.g. raw.githubusercontent.com for
/// a branch). Both are meant to be concatenated with a code_documents.source_file path by a consumer
/// to link straight to the source - this CLI does not compute or validate that concatenation itself.
/// </summary>
[Migration(20260831120000)]
public sealed class AddGitUrlsToProjects : Migration
{
    public override void Up()
    {
        Alter.Table("projects")
            .AddColumn("git_url").AsString().Nullable()
            .AddColumn("git_raw_url").AsString().Nullable();
    }

    public override void Down()
    {
        Delete.Column("git_url").FromTable("projects");
        Delete.Column("git_raw_url").FromTable("projects");
    }
}
