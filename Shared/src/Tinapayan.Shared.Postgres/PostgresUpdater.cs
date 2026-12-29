using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// <see cref="IDatabaseUpdater"/> over EF Core's migrations, as a restore brings an older backup up to date
/// (PostgresBackups). EF Core takes its migration lock while it applies them, so two copies opening the same database at
/// once don't both apply them: the second finds nothing left to do. What the app changes in the data runs with them, as EF
/// Core's seeding, and one added after its migration ran here counts as an update too
/// (<see cref="AppDatabase{TContext}.OverdueChanges"/>): with no migration to apply, only a migrate would make it.
/// </summary>
/// <param name="app">The app's DbContext, words and names.</param>
/// <param name="backups">Takes the backup before an update. A backup that can't be taken stops the update: none goes ahead without a way back.</param>
/// <param name="moveFrom">
/// The database the app had to itself before the shop's apps shared one, when this is the shared one: where the app's section
/// holds nothing yet, its data is moved in from there (<see cref="IDatabaseBackups.MoveInAsync"/>). Null anywhere else.
/// </param>
public class PostgresUpdater<TContext>(IDbContextFactory<TContext> dbContextFactory, AppDatabase<TContext> app, IDatabaseBackups backups, string? moveFrom = null) : IDatabaseUpdater
    where TContext : DbContext
{
    /// <summary>
    /// Why a database with the app's updates both in its section and where they were before is refused: a tool other than the
    /// app filled the section beside the data, and the app would open on the one that isn't it.
    /// </summary>
    public const string InTwoPlacesText =
        "This database holds the app's tables in two places, its own section and where an earlier version kept them, so it wasn't opened. Ask whoever looks after the database to remove the one that's empty.";

    public async Task<DatabaseUpdate> UpdateAsync(Action<int>? applying, CancellationToken cancellationToken) =>
        await UpdateAsync(await backups.RecoverInterruptedRestoreAsync(cancellationToken), applying, cancellationToken);

    private async Task<DatabaseUpdate> UpdateAsync(bool recovered, Action<int>? applying, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var database = dbContext.Database;
        List<string> known = [.. database.GetMigrations()];

        await RefuseWhereOtherPcHasNoneAsync(dbContext, cancellationToken);

        // A new PC, or a database name not used before: made, with every update, and nothing to back up.
        var creator = database.GetService<IRelationalDatabaseCreator>();
        if (moveFrom is not null && !await creator.ExistsAsync(cancellationToken))
        {
            await creator.CreateAsync(cancellationToken);
        }
        else if (!await creator.ExistsAsync(cancellationToken))
        {
            applying?.Invoke(known.Count);
            await database.MigrateAsync(cancellationToken);
            return new DatabaseUpdate(known.Count, null, Created: true, recovered);
        }

        List<string> applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
        if (applied.Count == 0)
        {
            await using var turn = await DatabaseSections.TakeFirstUpdateAsync(database.GetConnectionString()!, cancellationToken);
            applied = [.. await database.GetAppliedMigrationsAsync(cancellationToken)];
            if (applied.Count == 0)
            {
                return await FirstUpdateAsync(dbContext, known, recovered, applying, cancellationToken);
            }
        }

        // One question of the server at every start: what's there is only read where there's anything.
        var atEarlier = DatabaseSections.AtEarlier(database.GetConnectionString()!);
        if (await DatabaseSections.IsSetUpAsync(atEarlier, cancellationToken))
        {
            await using var earlier = app.Open(atEarlier);
            if ((await earlier.Database.GetAppliedMigrationsAsync(cancellationToken)).Intersect(known, StringComparer.Ordinal).Any())
            {
                throw new BusinessRuleException(InTwoPlacesText);
            }
        }

        var updates = BackupRules.DatabaseUpdatesNeeded(applied, known, app.Words, app.Oldest).Count;
        if (app.OverdueChanges is { } overdue)
        {
            updates += await overdue(dbContext, applied, false, cancellationToken);
        }

        if (updates == 0)
        {
            return new DatabaseUpdate(0, null, Created: false, recovered);
        }

        applying?.Invoke(updates);
        var backup = await backups.BackUpAsync(BackupKind.BeforeUpdate, cancellationToken);
        await database.MigrateAsync(cancellationToken);
        return new DatabaseUpdate(updates, backup, Created: false, recovered);
    }

    /// <summary>
    /// The PC that holds the database is the one the app makes it on, or moves it to: from another, one with nothing of the
    /// app's in it is refused, as the section made there would keep that PC's next update from moving the data in.
    /// </summary>
    private static async Task RefuseWhereOtherPcHasNoneAsync(TContext dbContext, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnectionStringBuilder(dbContext.Database.GetConnectionString());
        if (ServerConnections.OtherPcOf(connection) is { } holder
            && (!await dbContext.Database.GetService<IRelationalDatabaseCreator>().ExistsAsync(cancellationToken)
                || !(await dbContext.Database.GetAppliedMigrationsAsync(cancellationToken)).Any()))
        {
            throw new BusinessRuleException(
                $"The database is on {holder}, where {connection.Database} holds none of this app's data yet. Install or update the app on {holder} first, then open it here.");
        }
    }

    /// <summary>
    /// The app's first update of a database it has no section in: one from before there were sections, whose tables become
    /// the section (DatabaseSections.TakeInAsync) after a backup, as one update more; or one with room for it, empty or
    /// another app's section beside, given the data the app had in a database of its own (<c>moveFrom</c>), or else every
    /// update as a new database is. One whose tables are in neither place this
    /// app keeps its own is refused, as it's some other program's.
    /// </summary>
    private async Task<DatabaseUpdate> FirstUpdateAsync(
        TContext dbContext, List<string> known, bool recovered, Action<int>? applying, CancellationToken cancellationToken)
    {
        var connectionString = dbContext.Database.GetConnectionString()!;
        var atEarlier = DatabaseSections.AtEarlier(connectionString);
        await using var earlier = app.Open(atEarlier);

        // Asked of EF Core only where there are any: in the database the apps share, the public schema isn't this account's to look in.
        List<string> applied = await DatabaseSections.IsSetUpAsync(atEarlier, cancellationToken)
            ? [.. await earlier.Database.GetAppliedMigrationsAsync(cancellationToken)]
            : [];
        if (applied.Count == 0 && !await HoldsTablesAsync(connectionString, cancellationToken))
        {
            if (moveFrom is not null && await backups.MoveInAsync(moveFrom, () => applying?.Invoke(1), cancellationToken) is { } moved)
            {
                return new DatabaseUpdate(moved.UpdatesApplied, moved.Backup, Created: false, recovered, moved);
            }

            applying?.Invoke(known.Count);
            await dbContext.Database.MigrateAsync(cancellationToken);
            return new DatabaseUpdate(known.Count, null, Created: false, recovered);
        }

        var updates = BackupRules.DatabaseUpdatesNeeded(applied, known, app.Words, app.Oldest).Count + 1;
        if (app.OverdueChanges is { } overdue)
        {
            updates += await overdue(earlier, applied, false, cancellationToken);
        }

        applying?.Invoke(updates);
        var backup = await backups.BackUpAsync(BackupKind.BeforeUpdate, cancellationToken);
        await DatabaseSections.TakeInAsync(connectionString, cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);
        return new DatabaseUpdate(updates, backup, Created: false, recovered);
    }

    /// <summary>Whether the app's section, or the schema it kept its tables in before it had one, holds any table.</summary>
    private static async Task<bool> HoldsTablesAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return await DatabaseSections.HoldsTablesAsync(connection, DatabaseSections.Of(connectionString)!, cancellationToken)
            || await DatabaseSections.HoldsTablesAsync(connection, DatabaseSections.Earlier, cancellationToken);
    }
}
