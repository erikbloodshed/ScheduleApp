using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Server;

/// <summary>
/// The database brought up to this build by ScheduleApp Server: made, or backed up and migrated, and moved into the one the shop's
/// apps share where it isn't there yet (the repository's docs/adr/0004).
/// </summary>
internal static class DatabaseUpdateRun
{
    /// <summary>
    /// --update-database: what it did said, and the exit code, 1 for a database a newer server has updated. Setup runs it
    /// before it starts the service (docs/adr/0026), so an update that can't be made is setup's to say and put back. A server
    /// started without it does the same itself (<see cref="DatabaseBeforeServing"/>).
    /// </summary>
    public static Task<int> CommandAsync(WebApplication app) => DatabaseUpdateCommand.RunAsync(
        app.Services.GetRequiredService<IDatabaseUpdater>(),
        DatabaseUpdateCommand.RefusalsOf(DatabaseBackups.App.Words, DatabaseBackups.App.Oldest),
        new NpgsqlConnectionStringBuilder(app.Configuration.GetConnectionString("Default")).Database!,
        backupsFolder: null, Console.Out, Console.Error, CancellationToken.None);
}
