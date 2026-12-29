using System.Security.AccessControl;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Infrastructure.Services;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Services;

/// <summary>
/// DatabaseUpdater, which --update-database and ScheduleApp Server's start both run: a new database is made, one a newer
/// server updated is refused, and one up to date is left alone. They work on a scratch database, made and dropped here.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class DatabaseUpdaterTests(DatabaseFixture fixture) : PersistenceTestBase(fixture), IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "scheduleapp-updater-tests", Guid.NewGuid().ToString("N"));

    private DatabaseBackups _backups = null!;

    // Unpooled, so no connection is left open to keep the scratch database from being dropped.
    private string ScratchConnectionString =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = "scheduleapp_test_infrastructure_updater", Pooling = false }.ConnectionString;

    [Before(Test)]
    public Task DropScratchBeforeAsync()
    {
        _backups = new DatabaseBackups(new ScratchFactory(ScratchConnectionString), _folder);
        return DropScratchAsync();
    }

    [After(Test)]
    public async Task DropScratchAfterAsync()
    {
        await DropScratchAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _backups?.Dispose();
    }

    // Not EnsureDeleted: Npgsql drops WITH (FORCE), which also tries to end an autovacuum worker, and an account that isn't
    // a superuser may not. A plain drop stops the worker itself; this account's own connections are ended first.
    private async Task DropScratchAsync()
    {
        var scratch = new NpgsqlConnectionStringBuilder(ScratchConnectionString).Database!;
        var maintenance = new NpgsqlConnectionStringBuilder(ScratchConnectionString) { Database = "postgres" };
        await using var connection = new NpgsqlConnection(maintenance.ConnectionString);
        await connection.OpenAsync(Cancellation);
        await using var disconnect = new NpgsqlCommand(
            "SELECT pg_terminate_backend(pid, 5000) FROM pg_stat_activity "
            + "WHERE datname = @name AND backend_type = 'client backend' AND usename = current_user",
            connection);
        disconnect.Parameters.AddWithValue("name", scratch);
        await disconnect.ExecuteNonQueryAsync(Cancellation);
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{scratch}\"", connection);
        await drop.ExecuteNonQueryAsync(Cancellation);
    }

    private static List<string> AllUpdates()
    {
        using var dbContext = new ScheduleAppDbContext(ScheduleAppDbContext.CreateOptions("Host=localhost"));
        return [.. dbContext.Database.GetMigrations()];
    }

    private DatabaseUpdater Updater() => new(new ScratchFactory(ScratchConnectionString), _backups);

    private ScheduleAppDbContext Scratch() => new(ScheduleAppDbContext.CreateOptions(ScratchConnectionString));

    [Test]
    public async Task A_new_database_is_made_with_every_update_and_nothing_to_back_up()
    {
        var update = await Updater().UpdateAsync(applying: null, Cancellation);

        update.Should().Be(new DatabaseUpdate(AllUpdates().Count, Backup: null, Created: true));
        _backups.List().Should().BeEmpty();
    }

    [Test]
    public async Task A_database_a_newer_server_updated_is_refused()
    {
        await using (var dbContext = Scratch())
        {
            await dbContext.Database.MigrateAsync(Cancellation);
            await dbContext.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"__EFMigrationsHistory\" (migration_id, product_version) VALUES ('29991231000000_FromANewerServer', '11.0.0')", Cancellation);
        }

        var updating = () => Updater().UpdateAsync(applying: null, Cancellation);

        (await updating.Should().ThrowAsync<BusinessRuleException>()).WithMessage(DatabaseBackups.App.Words.DatabaseFromLaterVersionText);
    }

    [Test]
    public async Task A_database_up_to_date_has_nothing_to_do()
    {
        var update = await new DatabaseUpdater(new ScratchFactory(ConnectionString), _backups).UpdateAsync(applying: null, Cancellation);

        update.Should().Be(new DatabaseUpdate(Applied: 0, Backup: null, Created: false));
        _backups.List().Should().BeEmpty();
    }

    /// <summary>
    /// The backups folder is the service's, closed to other Windows users: a backup by another account leaves who may use it as
    /// it was.
    /// </summary>
    [Test]
    public async Task A_backup_leaves_the_folders_permissions_to_setup()
    {
        Directory.CreateDirectory(_folder);
        var before = new DirectoryInfo(_folder).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        await Updater().UpdateAsync(applying: null, Cancellation);

        IServerBackups server = _backups;
        var path = await server.BackUpAsync(BackupKind.Manual, Cancellation);

        server.List().Should().ContainSingle().Which.Name.Should().Be(Path.GetFileName(path));
        new DirectoryInfo(_folder).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access).Should().Be(before);
    }

    private sealed class ScratchFactory(string connectionString) : IDbContextFactory<ScheduleAppDbContext>
    {
        public ScheduleAppDbContext CreateDbContext() => new(ScheduleAppDbContext.CreateOptions(connectionString));
    }
}
