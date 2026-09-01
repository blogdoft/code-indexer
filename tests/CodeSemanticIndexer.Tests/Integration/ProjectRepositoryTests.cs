using CodeSemanticIndexer.Migrations;
using CodeSemanticIndexer.Persistence;
using FluentMigrator.Runner;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;
using Testcontainers.PostgreSql;

namespace CodeSemanticIndexer.Tests.Integration;

/// <summary>
/// Exercises <see cref="ProjectRepository"/> against a disposable PostgreSQL + pgvector container
/// via Testcontainers. See "Tests" in README for how to run this alongside the other integration
/// tests.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ProjectRepositoryTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("pgvector/pgvector:pg16")
        .Build();

    private NpgsqlDataSource _dataSource = null!;
    private ServiceProvider _migrationProvider = null!;
    private ProjectRepository _repository = null!;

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

        _repository = new ProjectRepository(_dataSource, _migrationProvider.GetRequiredService<DatabaseMigrator>());
        await _repository.EnsureSchemaAsync();
    }

    public async Task DisposeAsync()
    {
        await _migrationProvider.DisposeAsync();
        await _dataSource.DisposeAsync();
        await _container.DisposeAsync();
    }

    [Fact]
    public async Task Should_CreateProject_When_NameIsNew()
    {
        var id = await _repository.EnsureProjectAsync("MyApp");

        id.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Should_ReuseSameId_When_EnsureProjectCalledTwiceWithSameName()
    {
        var first = await _repository.EnsureProjectAsync("MyApp");
        var second = await _repository.EnsureProjectAsync("MyApp");

        second.ShouldBe(first);
    }

    [Fact]
    public async Task Should_ListProjectsOrderedByName_When_MultipleProjectsExist()
    {
        await _repository.EnsureProjectAsync("Zeta");
        await _repository.EnsureProjectAsync("Alpha");

        var projects = await _repository.ListProjectsAsync();

        projects.Select(p => p.name).ShouldBe(["Alpha", "Zeta"]);
    }

    [Fact]
    public async Task Should_ReturnEmptyList_When_NoProjectsExist()
    {
        var projects = await _repository.ListProjectsAsync();

        projects.ShouldBeEmpty();
    }

    [Fact]
    public async Task Should_StoreGitUrls_When_ProjectIsCreatedWithThem()
    {
        await _repository.EnsureProjectAsync("MyApp", "https://github.com/acme/my-app/blob/main", "https://raw.githubusercontent.com/acme/my-app/main");

        var project = (await _repository.ListProjectsAsync()).Single();

        project.gitUrl.ShouldBe("https://github.com/acme/my-app/blob/main");
        project.gitRawUrl.ShouldBe("https://raw.githubusercontent.com/acme/my-app/main");
    }

    [Fact]
    public async Task Should_KeepExistingGitUrls_When_EnsureProjectIsCalledAgainWithoutThem()
    {
        await _repository.EnsureProjectAsync("MyApp", "https://github.com/acme/my-app/blob/main", "https://raw.githubusercontent.com/acme/my-app/main");

        await _repository.EnsureProjectAsync("MyApp");

        var project = (await _repository.ListProjectsAsync()).Single();

        project.gitUrl.ShouldBe("https://github.com/acme/my-app/blob/main");
        project.gitRawUrl.ShouldBe("https://raw.githubusercontent.com/acme/my-app/main");
    }
}
