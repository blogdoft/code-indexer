using CodeSemanticIndexer;
using CodeSemanticIndexer.Cli;
using CodeSemanticIndexer.Configuration;
using CodeSemanticIndexer.Embeddings;
using CodeSemanticIndexer.Indexing;
using CodeSemanticIndexer.Input;
using CodeSemanticIndexer.Migrations;
using CodeSemanticIndexer.Persistence;
using FluentMigrator.Runner;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

var parseResult = CommandLineParser.Parse(args);

if (parseResult.ShowHelp)
{
    Console.WriteLine(CommandLineParser.HelpText);
    return ExitCode.Success;
}

if (parseResult.Error is not null)
{
    Console.Error.WriteLine($"Error: {parseResult.Error}");
    Console.Error.WriteLine();
    Console.Error.WriteLine(CommandLineParser.HelpText);
    return ExitCode.InvalidCommandLine;
}

var cliOptions = parseResult.Options!;

using var cancellationSource = new CancellationTokenSource();
var cancelRequested = false;
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    if (cancelRequested)
    {
        return;
    }

    cancelRequested = true;
    Console.Error.WriteLine();
    Console.Error.WriteLine("Cancellation requested - finishing the in-flight batch, then stopping...");
    cancellationSource.Cancel();
};

var environmentName = cliOptions.EnvironmentName
    ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
    ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .AddJsonFile($"appsettings.{environmentName}.json", optional: true, reloadOnChange: false)
    .AddEnvironmentVariables()
    .AddUserSecrets<Program>()
    .Build();

using var loggerFactory = LoggerFactory.Create(builder =>
{
    builder
        .AddSimpleConsole(o =>
        {
            o.SingleLine = true;
            o.TimestampFormat = "HH:mm:ss ";
        })
        .SetMinimumLevel(cliOptions.Verbose ? LogLevel.Debug : LogLevel.Information);
});

var logger = loggerFactory.CreateLogger("CodeSemanticIndexer");

try
{
    var embeddingOptions = configuration.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new EmbeddingOptions();
    var indexingOptions = configuration.GetSection(IndexingOptions.SectionName).Get<IndexingOptions>() ?? new IndexingOptions();

    var connectionString = configuration.GetConnectionString("Database");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new ConfigurationValidationException(
            "ConnectionStrings:Database is required (see appsettings.json / appsettings.Example.json).");
    }

    await using var provider = BuildServiceProvider(loggerFactory, embeddingOptions, indexingOptions, connectionString);
    var projectRepository = provider.GetRequiredService<IProjectRepository>();

    if (cliOptions.Command == CliCommand.Migrate)
    {
        await projectRepository.EnsureSchemaAsync(cancellationSource.Token);
        Console.WriteLine("Database schema is up to date.");
        return ExitCode.Success;
    }

    if (cliOptions.Command == CliCommand.ListProjects)
    {
        await projectRepository.EnsureSchemaAsync(cancellationSource.Token);
        var projects = await projectRepository.ListProjectsAsync(cancellationSource.Token);
        PrintProjects(projects);
        return ExitCode.Success;
    }

    if (!File.Exists(cliOptions.InputFile))
    {
        throw new InputFileNotFoundException(cliOptions.InputFile!);
    }

    WarnOnUnexpectedExtension(cliOptions.InputFile, logger);

    var embeddingGenerator = provider.GetRequiredService<EmbeddingGeneratorResolver>().Resolve(embeddingOptions);
    try
    {
        await projectRepository.EnsureSchemaAsync(cancellationSource.Token);

        var projectName = ResolveProjectName(cliOptions.ProjectName, cliOptions.InputFile);
        var (gitUrl, gitRawUrl) = ResolveGitUrls(cliOptions, cliOptions.InputFile);
        var projectId = await projectRepository.EnsureProjectAsync(projectName, gitUrl, gitRawUrl, cancellationToken: cancellationSource.Token);

        PrintRunHeader(cliOptions.InputFile, embeddingOptions, connectionString, projectName, gitUrl, gitRawUrl);

        var indexer = new SemanticIndexer(
            provider.GetRequiredService<ISemanticDocumentReader>(),
            embeddingGenerator,
            provider.GetRequiredService<ICodeDocumentRepository>(),
            projectId,
            embeddingOptions,
            indexingOptions,
            provider.GetRequiredService<ILogger<SemanticIndexer>>());

        var result = await indexer.RunAsync(cliOptions.InputFile, cancellationSource.Token);

        PrintSummary(result);

        return result.Failures > 0 ? ExitCode.UnhandledError : ExitCode.Success;
    }
    finally
    {
        if (embeddingGenerator is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
catch (OperationCanceledException) when (cancellationSource.IsCancellationRequested)
{
    Console.Error.WriteLine("Run cancelled.");
    return ExitCode.Cancelled;
}
catch (CodeSemanticIndexerException ex)
{
    logger.LogError("{Message}", ex.Message);
    return ex.ExitCode;
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Unhandled error.");
    return ExitCode.UnhandledError;
}

/// <summary>
/// Composition root: wires every embedding provider module, the Dapper/FluentMigrator-backed
/// repository and the CLI's other collaborators into a single container. The chosen
/// <see cref="IEmbeddingGenerator"/> is deliberately NOT registered here (see
/// <see cref="EmbeddingGeneratorResolver"/>) - which one to construct is only known once
/// Embeddings:Provider has been read, and modules must not know about each other to pick a winner.
/// </summary>
static ServiceProvider BuildServiceProvider(
    ILoggerFactory loggerFactory, EmbeddingOptions embeddingOptions, IndexingOptions indexingOptions, string connectionString)
{
    var services = new ServiceCollection();

    services.AddSingleton(loggerFactory);
    services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));

    services.AddSingleton(embeddingOptions);
    services.AddSingleton(indexingOptions);

    services.AddOpenAiEmbeddingProviders();
    services.AddOllamaEmbeddingProvider();
    services.AddLocalEmbeddingProvider();
    services.AddSingleton<EmbeddingGeneratorResolver>();

    var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
    dataSourceBuilder.UseVector();
    services.AddSingleton(dataSourceBuilder.Build());

    services.AddFluentMigratorCore()
        .ConfigureRunner(rb => rb
            .AddPostgres()
            .WithGlobalConnectionString(connectionString)
            .ScanIn(typeof(InitialSchema).Assembly).For.Migrations())
        .AddLogging(lb => lb.AddFluentMigratorConsole());
    services.AddSingleton<DatabaseMigrator>();

    services.AddSingleton<ICodeDocumentRepository, CodeDocumentRepository>();
    services.AddSingleton<IProjectRepository, ProjectRepository>();
    services.AddSingleton<ISemanticDocumentReader, JsonlSemanticDocumentReader>();

    return services.BuildServiceProvider();
}

/// <summary>
/// Resolves the project every document in this run belongs to: an explicitly given name always
/// wins; otherwise, when standard input is a real terminal, the user is prompted for one (blank
/// falls through to detection); a non-interactive session (input redirected/piped, e.g. CI) skips
/// the prompt entirely and goes straight to detection.
/// </summary>
static string ResolveProjectName(string? providedName, string inputFile)
{
    if (!string.IsNullOrWhiteSpace(providedName))
    {
        return providedName.Trim();
    }

    if (Console.IsInputRedirected)
    {
        return ProjectNameResolver.DetectFromPath(inputFile);
    }

    Console.Write("Project name (leave blank to detect from git/folder): ");
    var typed = Console.ReadLine();
    return ProjectNameResolver.Resolve(typed, inputFile);
}

/// <summary>
/// Resolves the git_url/git_raw_url to register with the project, if any: <c>--no-git-remote</c>
/// always skips; otherwise a git repository must be detected with both a remote and a branch, and
/// its host's URL shape either recognized (GitHub/GitLab) or picked by the user. Unless
/// <c>--git-remote</c> forced the decision, the user must also consent - via an interactive prompt
/// when one is possible, or not at all in a non-interactive session (input redirected/piped, e.g.
/// CI), matching <see cref="ResolveProjectName"/>'s interactivity guard. Never throws - an
/// unresolvable step is only ever a silent (or single info-line) no-op.
/// </summary>
static (string? GitUrl, string? GitRawUrl) ResolveGitUrls(CommandLineOptions cliOptions, string inputFile)
{
    if (cliOptions.UseGitRemote == false)
    {
        return (null, null);
    }

    if (GitRepositoryDetector.Detect(inputFile) is not { remoteUrl: { } remoteUrl, branch: { } branch })
    {
        return (null, null);
    }

    if (GitRemoteUrlParser.Parse(remoteUrl) is not { } remote)
    {
        return (null, null);
    }

    if (cliOptions.UseGitRemote is null)
    {
        if (Console.IsInputRedirected)
        {
            return (null, null);
        }

        Console.WriteLine($"Git repository detected: {remote.host}/{remote.ownerPath}/{remote.repositoryName} (branch: {branch})");
        Console.Write("Register this repository's URL with the project? [y/N]: ");
        if (!IsYesAnswer(Console.ReadLine()))
        {
            return (null, null);
        }
    }

    var flavor = GitHostUrlBuilder.InferFlavor(remote.host);
    if (flavor is null)
    {
        if (Console.IsInputRedirected)
        {
            Console.WriteLine($"Could not detect the git host type for '{remote.host}'; skipping git URL registration.");
            return (null, null);
        }

        Console.WriteLine($"Could not detect the git host type for '{remote.host}'.");
        Console.Write("Select a URL format - [1] GitHub-style  [2] GitLab-style  [3] Forgejo/Gitea-style, Enter to skip: ");
        flavor = Console.ReadLine()?.Trim() switch
        {
            "1" => GitHostFlavor.GitHub,
            "2" => GitHostFlavor.GitLab,
            "3" => GitHostFlavor.ForgejoOrGitea,
            _ => null,
        };

        if (flavor is null)
        {
            return (null, null);
        }
    }

    var (gitUrl, gitRawUrl) = GitHostUrlBuilder.BuildUrls(remote, branch, flavor.Value);
    return (gitUrl, gitRawUrl);
}

static bool IsYesAnswer(string? answer) =>
    answer is not null && (answer.Trim().Equals("y", StringComparison.OrdinalIgnoreCase) || answer.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase));

static void PrintProjects(IReadOnlyList<ProjectRecord> projects)
{
    if (projects.Count == 0)
    {
        Console.WriteLine("No projects found.");
        return;
    }

    Console.WriteLine($"{"Id",6}  {"Name",-40}  {"Created At",-22}  {"Git URL",-50}  {"Git Raw URL"}");
    foreach (var project in projects)
    {
        Console.WriteLine(
            $"{project.id,6}  {project.name,-40}  {project.createdAt,-22:u}  {project.gitUrl ?? "-",-50}  {project.gitRawUrl ?? "-"}");
    }
}

static void WarnOnUnexpectedExtension(string path, ILogger logger)
{
    var extension = Path.GetExtension(path);
    string[] expected = [".jsonl", ".ndjson", ".json"];
    if (!expected.Contains(extension, StringComparer.OrdinalIgnoreCase))
    {
        logger.LogWarning(
            "Input file '{Path}' does not have one of the expected extensions ({Expected}); attempting to read it as JSON Lines anyway.",
            path, string.Join(", ", expected));
    }
}

static void PrintRunHeader(
    string inputFile, EmbeddingOptions embeddingOptions, string connectionString, string projectName, string? gitUrl, string? gitRawUrl)
{
    Console.WriteLine("Input:");
    Console.WriteLine(Path.GetFullPath(inputFile));
    Console.WriteLine();
    Console.WriteLine("Project:");
    Console.WriteLine(projectName);
    Console.WriteLine();

    if (gitUrl is not null)
    {
        Console.WriteLine("Git URL:");
        Console.WriteLine(gitUrl);
        Console.WriteLine();
    }

    if (gitRawUrl is not null)
    {
        Console.WriteLine("Git raw URL:");
        Console.WriteLine(gitRawUrl);
        Console.WriteLine();
    }

    Console.WriteLine("Embedding provider:");
    Console.WriteLine(embeddingOptions.Provider);
    Console.WriteLine();
    Console.WriteLine("Model:");
    Console.WriteLine(embeddingOptions.Model);
    Console.WriteLine();
    Console.WriteLine("Database:");
    Console.WriteLine(DescribeDatabase(connectionString));
    Console.WriteLine();
    Console.WriteLine("Reading documents...");
    Console.WriteLine();
}

static string DescribeDatabase(string connectionString)
{
    try
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        return $"{builder.Database} (host: {builder.Host}:{builder.Port})";
    }
    catch (Exception)
    {
        return "<unparsable connection string>";
    }
}

static void PrintSummary(IndexingResult result)
{
    Console.WriteLine();
    Console.WriteLine($"Documents read:        {result.DocumentsRead,10:N0}");
    Console.WriteLine($"Documents skipped:      {result.DocumentsSkippedEmpty,10:N0}");
    Console.WriteLine($"Documents unchanged:    {result.DocumentsUnchanged,10:N0}");
    Console.WriteLine($"Documents duplicate:    {result.DocumentsDuplicate,10:N0}");
    Console.WriteLine($"Embeddings generated:   {result.EmbeddingsGenerated,10:N0}");
    Console.WriteLine($"Documents indexed:      {result.DocumentsIndexed,10:N0}");
    Console.WriteLine($"Failures:               {result.Failures,10:N0}");
    Console.WriteLine();

    if (result.EmbeddingDimensions is { } dimensions)
    {
        Console.WriteLine("Embedding dimensions:");
        Console.WriteLine(dimensions);
        Console.WriteLine();
    }

    Console.WriteLine("Elapsed:");
    Console.WriteLine(result.Elapsed);
}
