using System.Globalization;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// How setup reaches PostgreSQL 19: its psql, on its port, as the app's role, the role's password in a pgpass.conf (the
/// Windows user installing's own, the repository's docs/adr/0003), so no password is ever on a command line.
/// </summary>
/// <param name="Host">The PC it's on: this one, or another of the shop's, reached encrypted.</param>
public sealed record PostgresTarget(string Bin, int Port, string Role, string PassFile, string Host = PostgresTarget.ThisPc)
{
    public const string ThisPc = "localhost";

    /// <summary>What psql, pg_dump and pg_restore are told besides their arguments.</summary>
    internal Dictionary<string, string> Settings()
    {
        var settings = new Dictionary<string, string> { ["PGPASSFILE"] = PassFile, ["PGCLIENTENCODING"] = "UTF8" };
        foreach (var (name, value) in Host == ThisPc ? new Dictionary<string, string>() : OtherPcRules.Secured)
        {
            settings[name] = value;
        }

        return settings;
    }
}

/// <summary>SQL run through psql, as the role, stopping at the first error, which comes back in PostgreSQL's words.</summary>
public static class Psql
{
    private static readonly TimeSpan EveryoneOutWithin = TimeSpan.FromSeconds(30);

    /// <summary>
    /// SQL holding a secret (a role's new password) run from a file in setup's rollback folder, which only administrators
    /// can open, so the secret is never on a command line for another program to see; the file deleted after.
    /// </summary>
    public static async Task RunSecretAsync(TransactionContext context, PostgresTarget target, string sql, CancellationToken ct)
    {
        var file = context.NewCopyPath("secret.sql");
        await File.WriteAllTextAsync(file, sql, new System.Text.UTF8Encoding(false), ct).ConfigureAwait(false);
        try
        {
            var result = await context.Windows.Programs.RunAsync(Path.Combine(target.Bin, "psql.exe"),
                ["-h", target.Host, "-p", target.Port.ToString(CultureInfo.InvariantCulture), "-U", target.Role, "-d", "postgres", "--no-password",
                    "--no-psqlrc", "-v", "ON_ERROR_STOP=1", "-q", "-f", file],
                target.Settings(), null, ct).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"PostgreSQL refused: {result.Said}");
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static Task<string> RunAsync(TransactionContext context, PostgresTarget target, string sql, CancellationToken ct) =>
        RunInAsync(context, target, "postgres", sql, ct);

    /// <summary>SQL run in <paramref name="database"/>, all of it or none.</summary>
    public static async Task<string> RunInAsync(TransactionContext context, PostgresTarget target, string database, string sql, CancellationToken ct)
    {
        var result = await context.Windows.Programs.RunAsync(Path.Combine(target.Bin, "psql.exe"),
            ["-h", target.Host, "-p", target.Port.ToString(CultureInfo.InvariantCulture), "-U", target.Role, "-d", Name(database), "--no-password",
                "--no-psqlrc", "-v", "ON_ERROR_STOP=1", "-q", "-At", "-c", sql],
            target.Settings(), null, ct).ConfigureAwait(false);
        return result.ExitCode == 0 ? result.Output.Trim() : throw new InvalidOperationException($"PostgreSQL refused: {result.Said}");
    }

    /// <summary>pg_dump or pg_restore on <paramref name="database"/>, as the role.</summary>
    public static async Task RunToolAsync(
        TransactionContext context, PostgresTarget target, string tool, string database, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await context.Windows.Programs.RunAsync(Path.Combine(target.Bin, tool + ".exe"),
            ["-h", target.Host, "-p", target.Port.ToString(CultureInfo.InvariantCulture), "-U", target.Role, "-d", Name(database), "--no-password", .. arguments],
            target.Settings(), null, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"PostgreSQL refused: {result.Said}");
        }
    }

    public static async Task<bool> DatabaseExistsAsync(TransactionContext context, PostgresTarget target, string database, CancellationToken ct) =>
        await RunAsync(context, target, $"SELECT count(*) FROM pg_database WHERE datname = '{Name(database)}'", ct).ConfigureAwait(false) == "1";

    /// <summary>
    /// Everyone out of the database and kept out (as Undo-Update.ps1 does): the role's own sessions ended, another's waited
    /// for, for up to 30 seconds, then the database let in again whatever happens.
    /// </summary>
    public static async Task WhileClosedAsync(TransactionContext context, PostgresTarget target, string database, Func<Task> work, CancellationToken ct)
    {
        await RunAsync(context, target, $"ALTER DATABASE \"{Name(database)}\" WITH ALLOW_CONNECTIONS false", ct).ConfigureAwait(false);
        try
        {
            var giveUpAt = DateTime.UtcNow + EveryoneOutWithin;
            while (true)
            {
                var left = (await RunAsync(context, target,
                    "SELECT count(*), count(pg_terminate_backend(pid)) FILTER (WHERE usename = current_user) FROM pg_stat_activity " +
                    $"WHERE datname = '{Name(database)}' AND pid <> pg_backend_pid() AND backend_type = 'client backend'", ct).ConfigureAwait(false)).Split('|')[0];
                if (left == "0")
                {
                    break;
                }

                if (DateTime.UtcNow > giveUpAt)
                {
                    throw new InvalidOperationException($"Something else kept using the database {database} (pgAdmin, a psql window): close it, then run setup again.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), ct).ConfigureAwait(false);
            }

            await work().ConfigureAwait(false);
        }
        finally
        {
            if (await DatabaseExistsAsync(context, target, database, CancellationToken.None).ConfigureAwait(false))
            {
                await RunAsync(context, target, $"ALTER DATABASE \"{Name(database)}\" WITH ALLOW_CONNECTIONS true", CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>The longest name PostgreSQL keeps: a longer one is cut short (NAMEDATALEN less one).</summary>
    public const int MaxNameLength = 63;

    /// <summary>A database's name as setup names them: letters, digits and underscores, so it's safe in SQL as it is.</summary>
    public static string Name(string database) =>
        database.Length > 0 && database.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            ? database
            : throw new ArgumentException($"\"{database}\" isn't a database name setup uses.", nameof(database));
}

/// <summary>
/// The shop's database copied aside before the new app's --update-database updates it (the repository's docs/adr/0003): CREATE DATABASE …
/// TEMPLATE, everyone out of it first. Undone by dropping the updated one and renaming the copy back; dropped once the
/// install is kept. Where there's no database yet, nothing to copy: undone by dropping the one the update makes.
/// </summary>
public sealed class CopyDatabaseStep(PostgresTarget target, string database, string title) : ITransactionStep
{
    // Named as it's captured, the name in the journal too, then made under it.
    private string? copy;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        copy = null;
        if (!await Psql.DatabaseExistsAsync(context, target, database, ct).ConfigureAwait(false))
        {
            return StepChanges.UndoneBy(new DropDatabaseUndo(target, database, Existed: false));
        }

        copy = CopyName(database, DateTime.Now);
        return new StepChanges([new RestoreDatabaseCopyUndo(target, database, copy)], [new DropDatabaseCommit(target, copy)]);
    }

    /// <summary>
    /// The copy's name: the database's, cut to leave room, then _setup_ and when it was made, at most 63 characters, the
    /// longest PostgreSQL keeps. A longer one would be cut short as it's made, and the copy then missed by its name as
    /// it's looked for, to put back or drop.
    /// </summary>
    public static string CopyName(string database, DateTime at)
    {
        var suffix = $"_setup_{at.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}";
        var name = Psql.Name(database);
        return name[..Math.Min(name.Length, Psql.MaxNameLength - suffix.Length)] + suffix;
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (copy is null)
        {
            return;
        }

        await Psql.WhileClosedAsync(context, target, database, async () =>
        {
            context.Faults.At("database closed");
            await Psql.RunAsync(context, target, $"CREATE DATABASE \"{copy}\" TEMPLATE \"{Psql.Name(database)}\"", ct).ConfigureAwait(false);
            context.Faults.At("database copied");
        }, ct).ConfigureAwait(false);
    }
}

/// <summary>The shop's database put back from its copy: the updated one dropped, the copy renamed back.</summary>
public sealed record RestoreDatabaseCopyUndo(PostgresTarget Target, string Database, string Copy) : UndoAction
{
    public override string Describe() => $"Put the database {Database} back as it was before the update";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (await Psql.DatabaseExistsAsync(context, Target, Copy, ct).ConfigureAwait(false))
        {
            if (await Psql.DatabaseExistsAsync(context, Target, Database, ct).ConfigureAwait(false))
            {
                await Psql.WhileClosedAsync(context, Target, Database,
                    () => Psql.RunAsync(context, Target, $"DROP DATABASE \"{Psql.Name(Database)}\"", ct), ct).ConfigureAwait(false);
            }

            await Psql.RunAsync(context, Target, $"ALTER DATABASE \"{Psql.Name(Copy)}\" RENAME TO \"{Psql.Name(Database)}\"", ct).ConfigureAwait(false);
        }

        // Let in again, should the copy have stopped with the database closed.
        if (await Psql.DatabaseExistsAsync(context, Target, Database, ct).ConfigureAwait(false))
        {
            await Psql.RunAsync(context, Target, $"ALTER DATABASE \"{Psql.Name(Database)}\" WITH ALLOW_CONNECTIONS true", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>A database setup made (or the update made for it), dropped again, everyone in it put out; one there before, left as it is.</summary>
public sealed record DropDatabaseUndo(PostgresTarget Target, string Database, bool Existed) : UndoAction
{
    public override string Describe() => Existed ? $"Left the database {Database} as it was" : $"Dropped the database {Database}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Existed)
        {
            await Psql.RunAsync(context, Target, $"DROP DATABASE IF EXISTS \"{Psql.Name(Database)}\" WITH (FORCE)", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The database's copy dropped once the install is kept, everyone out of it first, as the undo's drop is: a session in it
/// (pgAdmin, a psql window) would have it left whole beside the shop's.
/// </summary>
public sealed record DropDatabaseCommit(PostgresTarget Target, string Copy) : CommitAction
{
    public override string Describe() => $"Dropped the database {Copy}, the copy kept while the update ran";

    public override async Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (await Psql.DatabaseExistsAsync(context, Target, Copy, ct).ConfigureAwait(false))
        {
            await Psql.WhileClosedAsync(context, Target, Copy,
                () => Psql.RunAsync(context, Target, $"DROP DATABASE IF EXISTS \"{Psql.Name(Copy)}\"", ct), ct).ConfigureAwait(false);
        }
    }
}
