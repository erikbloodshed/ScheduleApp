using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>What the backups and the updates need to know of an app's database.</summary>
/// <typeparam name="TContext">The app's DbContext, with its migrations.</typeparam>
public sealed record AppDatabase<TContext>
    where TContext : DbContext
{
    /// <summary>A context of the app's own on the connection string it's given: a scratch database's, as the backups make one.</summary>
    public required Func<string, TContext> Open { get; init; }

    /// <summary>The app's own words for a backup or a database it refuses.</summary>
    public required BackupWords Words { get; init; }

    /// <summary>
    /// The advisory lock's first key a restore holds, with its scratch database's name as its second: the app's own, so no
    /// two apps on one server wait on each other.
    /// </summary>
    public required int SwapLockKey { get; init; }

    /// <summary>The advisory lock's first key a proof takes, with the scratch database's name as its second: the app's own too.</summary>
    public required int ProvingLockKey { get; init; }

    /// <summary>What a proof's private copy of a backup is named in the temporary folder, before a part of its own.</summary>
    public required string ProofCopyPrefix { get; init; }

    /// <summary>The app's settings file, as it's named to whoever has to say in it where PostgreSQL's tools are.</summary>
    public string SettingsFile { get; init; } = "appsettings.json";

    /// <summary>What a proof counts in the restored copy.</summary>
    public required IReadOnlyList<CountedTable> Counted { get; init; }

    /// <summary>The oldest update a database must have already for this version to bring it up to date, when there's one.</summary>
    public OldestUpdatable? Oldest { get; init; }

    /// <summary>
    /// How many of the one-time changes to the data the app makes as it migrates a database is due and hasn't had, though
    /// its migrations are applied: given the updates it has, and whether it's a backup's copy (or the app's own database).
    /// They count as updates, as only a migrate makes them. None when the app has none.
    /// </summary>
    public Func<TContext, IReadOnlyCollection<string>, bool, CancellationToken, Task<int>>? OverdueChanges { get; init; }
}

/// <summary>
/// A table a proof counts, and what its rows are to the staff: "raw materials". A backup is counted as it was taken, never
/// brought up to date first, so one from before a table was renamed still has it under its earlier name.
/// </summary>
public sealed record CountedTable(string What, string Table, string? EarlierName = null);
