using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Testing.Setup;

/// <summary>
/// An app itself in the database the shop's apps share as setup makes it (the repository's docs/adr/0004), on the tests' own
/// server: postgres's database, the app's role owning its section and let into nothing else. What the app does in a
/// database of its own, where its role may do anything, it has to do here too. Each app's Setup.Tests runs these on its
/// own context, updates and backups.
/// </summary>
public abstract class AppInTheSharedDatabase<TContext>(ScratchPostgres server, AppDescription app) : IDisposable
    where TContext : DbContext
{
    private const string OtherRole = "another_app";

    private readonly string root = Path.Combine(Path.GetTempPath(), $"{app.Role}-app-in-shared-tests", Guid.NewGuid().ToString("N"));

    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private string Database => app.Database;

    private string Earlier => app.EarlierDatabase!;

    private string BackupsFolder => Path.Combine(root, "Backups");

    /// <summary>The app's context on a connection, as it makes one.</summary>
    protected abstract TContext Open(string connectionString);

    protected abstract PostgresBackups<TContext> Backups(IDbContextFactory<TContext> dbContextFactory, string folder);

    protected abstract IDatabaseUpdater Updater(IDbContextFactory<TContext> dbContextFactory, IDatabaseBackups backups, string? moveFrom);

    /// <summary>Adds a record of the app's, by name.</summary>
    protected abstract void Add(TContext dbContext, string name);

    /// <summary>Those records' names.</summary>
    protected abstract IQueryable<string> Names(TContext dbContext);

    /// <summary>What else the app does to its data, at the end: start over, say. <paramref name="names"/> reads what it has.</summary>
    protected virtual Task AndThenAsync(PostgresBackups<TContext> backups, Func<Task<List<string>>> names) => Task.CompletedTask;

    [Test]
    public async Task The_data_is_moved_in_then_opened_backed_up_and_restored_beside_another_apps()
    {
        await MakeAsSetupDoesAsync();
        await using (var earlier = Open(As(app.Role, Earlier)))
        {
            await earlier.Database.MigrateAsync(Cancellation);
            await AddAsync(earlier, "Breads");
        }

        using var backups = Backups(App, BackupsFolder);
        var updater = Updater(App, backups, Earlier);

        (await updater.UpdateAsync(null, Cancellation)).Moved!.From.Should().Be(Earlier);
        (await updater.UpdateAsync(null, Cancellation)).Should().Be(new DatabaseUpdate(0, null, Created: false), "it opens as it is the next time");
        (await NamesAsync()).Should().Equal("Breads");

        var taken = await backups.BackUpAsync(BackupKind.Manual, Cancellation);
        await using (var dbContext = App.CreateDbContext())
        {
            await AddAsync(dbContext, "Cakes");
        }

        await backups.RestoreAsync(taken, Cancellation);
        (await NamesAsync()).Should().Equal("Breads");
        (await backups.ProveAsync(taken, Cancellation)).Updates.Should().BeGreaterThan(0);
        await backups.AnalyzeAsync(Cancellation);
        if (app.Api is { } api)
        {
            (await ReadAsync(As(api.ReaderRole, Database), $"SELECT count(*) FROM {app.Section}.\"__EFMigrationsHistory\"")).Should().BeOfType<long>()
                .Which.Should().BePositive("its API reads a restored section too");
        }

        await AndThenAsync(backups, NamesAsync);
        (await ReadAsync(As("postgres", Database), "SELECT count(*) FROM other.orders")).Should().Be(1L);
        (await ReadAsync(As("postgres", "postgres"), $"SELECT pg_get_userbyid(datdba)::text FROM pg_database WHERE datname = '{Database}'")).Should().Be("postgres");
    }

    [Test]
    public async Task A_new_shops_section_is_given_every_update()
    {
        await MakeAsSetupDoesAsync();
        using var backups = Backups(App, BackupsFolder);

        var update = await Updater(App, backups, Earlier).UpdateAsync(null, Cancellation);

        update.Applied.Should().BeGreaterThan(0);
        (await NamesAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task From_another_PC_a_section_with_nothing_in_it_is_left_for_the_PC_that_holds_it()
    {
        await MakeAsSetupDoesAsync();
        await File.AppendAllTextAsync(Path.Combine(server.Data, "pg_hba.conf"), $"host all {app.Role} samenet scram-sha-256\n", Cancellation);
        await ReadAsync(As("postgres", "postgres"), "SELECT pg_reload_conf()");

        // The PC's loopback by an address that isn't one an app takes for its own PC's, so it's another PC's as far as it can tell.
        var there = new DbContexts(Open, new NpgsqlConnectionStringBuilder(As(app.Role, Database)) { Host = "127.0.0.2", Passfile = null, Password = server.Password }.ConnectionString);
        using var backups = Backups(there, BackupsFolder);
        var opening = () => Updater(there, backups, null).UpdateAsync(null, Cancellation);

        (await opening.Should().ThrowAsync<BusinessRuleException>()).Which.Message.Should().Contain("Install or update the app on 127.0.0.2 first");
        (await ReadAsync(As("postgres", Database), $"SELECT count(*) FROM pg_tables WHERE schemaname = '{app.Section}'")).Should().Be(0L, "the next update there would take it for the app's data");

        // Once it's there, it opens from here too.
        using var here = Backups(App, BackupsFolder);
        await Updater(App, here, Earlier).UpdateAsync(null, Cancellation);
        (await opening()).Applied.Should().Be(0);
    }

    private string As(string role, string database) => new NpgsqlConnectionStringBuilder
    {
        Host = "localhost",
        Port = server.As(role).Port,
        Database = database,
        Username = role,
        Passfile = server.As(role).PassFile,
        Pooling = false,
    }.ConnectionString;

    private DbContexts App => new(Open, As(app.Role, Database));

    // The roles and the shared database, with another app's section in it, by setup's own steps.
    private async Task MakeAsSetupDoesAsync()
    {
        var superuser = server.As("postgres");
        foreach (var sql in (string[])[$"DROP DATABASE IF EXISTS {Database} WITH (FORCE)", $"DROP DATABASE IF EXISTS {Earlier} WITH (FORCE)",
            $"DROP ROLE IF EXISTS {app.Role}, {OtherRole}", $"CREATE ROLE {app.Role} LOGIN CREATEDB PASSWORD '{server.Password}'", $"CREATE ROLE {OtherRole} LOGIN"])
        {
            await ReadAsync(As("postgres", "postgres"), sql);
        }

        List<ITransactionStep> steps =
        [
            new MakeSectionStep(superuser, Database, isShared: true, "other", OtherRole, "Another app's section"),
            new MakeSectionStep(superuser, Database, isShared: true, app.Section, app.Role, "The app's section"),
        ];
        if (app.Api is { } api)
        {
            await ReadAsync(As("postgres", "postgres"), $"DROP ROLE IF EXISTS {api.ReaderRole}");
            await ReadAsync(As("postgres", "postgres"), $"CREATE ROLE {api.ReaderRole} LOGIN PASSWORD '{server.Password}'");
            steps.Add(new ReaderAccessStep(superuser, Database, app.Section, app.Role, api.ReaderRole, "Letting the reader in"));
        }

        var context = new TransactionContext(Path.Combine(root, "rollback"), null) { RetryDelays = [], Windows = new FakeWindows().Ports };
        var outcome = await new TransactionRunner(context, Path.Combine(root, "journal.jsonl")).RunAsync(steps, "tests", null, Cancellation);
        outcome.Result.Should().Be(TransactionResult.Committed, outcome.Failure?.Message);
        await ReadAsync(As("postgres", Database), "CREATE TABLE other.orders (id int); INSERT INTO other.orders VALUES (1)");
    }

    private async Task AddAsync(TContext dbContext, string name)
    {
        Add(dbContext, name);
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<List<string>> NamesAsync()
    {
        await using var dbContext = App.CreateDbContext();
        return await Names(dbContext).ToListAsync(Cancellation);
    }

    private static async Task<object?> ReadAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Cancellation);
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // The test's own SQL.
        command.CommandText = sql;
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync(Cancellation);
    }

    private sealed class DbContexts(Func<string, TContext> open, string connectionString) : IDbContextFactory<TContext>
    {
        public TContext CreateDbContext() => open(connectionString);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
