using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// An app's section of a database: the PostgreSQL schema holding its tables, its collation and EF Core's record of its
/// updates, so the shop's apps can share one database and each be updated, backed up and restored on its own
/// (the repository's docs/adr/0002). A connection names its section as its Search Path, so nothing else does: no migration,
/// model or query names a schema. A database from before there were sections has an app's tables in PostgreSQL's own
/// schema, <see cref="Earlier"/>, which becomes the app's section as it's first opened (<see cref="TakeInAsync"/>).
/// </summary>
public static class DatabaseSections
{
    /// <summary>The schema every PostgreSQL database has, where each app kept its tables before it had a section.</summary>
    public const string Earlier = "public";

    /// <summary>The database the shop's apps share, each in its section, as their setup makes it (docs/adr/0004).</summary>
    public const string Shared = "tinapayan";

    /// <summary>EF Core's record of an app's updates, in its section: a section with one is an app's.</summary>
    internal const string UpdatesTable = HistoryRepository.DefaultTableName;

    /// <summary><paramref name="connectionString"/> to <paramref name="section"/>, unless it names a section already.</summary>
    public static string In(string connectionString, string section) =>
        Of(connectionString) is null
            ? new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = section }.ConnectionString
            : connectionString;

    /// <summary><paramref name="connectionString"/> to where an app's tables were before it had a section (<see cref="Earlier"/>).</summary>
    public static string AtEarlier(string connectionString) =>
        new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = Earlier }.ConnectionString;

    /// <summary>
    /// <paramref name="connectionString"/> to <paramref name="section"/>, and to <see cref="Earlier"/> for a table that
    /// isn't there: for a server that only reads, which may start on a database no app has opened since it had sections.
    /// </summary>
    public static string OrEarlier(string connectionString, string section) =>
        new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = $"{Of(connectionString) ?? section},{Earlier}" }.ConnectionString;

    /// <summary>The section <paramref name="connectionString"/> names (the first, where it names more), or null when it names none.</summary>
    public static string? Of(string connectionString) =>
        new NpgsqlConnectionStringBuilder(connectionString).SearchPath is { Length: > 0 } path ? path.Split(',')[0].Trim() : null;

    /// <summary>
    /// Keeps EF Core's record of the updates in <paramref name="section"/>, which Migrate makes when it isn't there. Left
    /// to its default, EF Core would look for the record in whichever schema it came to first.
    /// </summary>
    public static NpgsqlDbContextOptionsBuilder InSection(this NpgsqlDbContextOptionsBuilder npgsql, string section) =>
        npgsql.MigrationsHistoryTable(UpdatesTable, section);

    /// <summary>
    /// Makes the tables an app had in <see cref="Earlier"/> its section, the one <paramref name="connectionString"/> names,
    /// by renaming the schema: nothing in it is read or written again, so it takes a moment whatever it holds. All or
    /// nothing, and once: two copies of the app opening the database together take turns, and the second finds it done.
    /// Nothing is done where the section has its updates already, or <see cref="Earlier"/> has none. The account must own
    /// the database, as each app's does one of its own.
    /// </summary>
    /// <returns>Whether the tables were moved.</returns>
    public static async Task<bool> TakeInAsync(string connectionString, CancellationToken cancellationToken)
    {
        var section = Of(connectionString) ?? throw new ArgumentException("The connection names no section.", nameof(connectionString));
        await using var connection = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var turn = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('take in ' || @section, 0))", connection, transaction))
        {
            turn.Parameters.AddWithValue("section", section);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        if (await HoldsUpdatesAsync(connection, section, cancellationToken) || !await HoldsUpdatesAsync(connection, Earlier, cancellationToken))
        {
            return false;
        }

        // The section is dropped first if it was made and left empty; with anything in it, the drop refuses. The public
        // schema is made again as PostgreSQL makes it, for the tools that expect one. It let everyone in, which an app's
        // section doesn't.
        var quoted = Quote(section);
        await using var move = new NpgsqlCommand(
            $"""
            DROP SCHEMA IF EXISTS {quoted};
            ALTER SCHEMA {Earlier} RENAME TO {quoted};
            ALTER SCHEMA {quoted} OWNER TO CURRENT_USER;
            REVOKE ALL ON SCHEMA {quoted} FROM PUBLIC;
            CREATE SCHEMA {Earlier};
            GRANT USAGE ON SCHEMA {Earlier} TO PUBLIC;
            """,
            connection,
            transaction);
        await move.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// A connection holding the database's first update for a section, once whoever is at it is done: two copies of the app
    /// opening a database from before there were sections would each find it part-way through the other's. It lets go as the
    /// connection closes, however that comes about.
    /// </summary>
    public static async Task<NpgsqlConnection> TakeFirstUpdateAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, CommandTimeout = 0 }.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var turn = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended('first update of ' || @section, 0))", connection);
            turn.Parameters.AddWithValue("section", Of(connectionString)!);
            await turn.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// Whether the section <paramref name="connectionString"/> names has an app's updates: what a backup is told to keep to.
    /// Without, the app's tables are still where they were before there were sections, in a database of its own.
    /// </summary>
    public static async Task<bool> IsSetUpAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return await HoldsUpdatesAsync(connection, Of(connectionString)!, cancellationToken);
    }

    /// <summary>Whether <paramref name="section"/> has a record of an app's updates.</summary>
    internal static async Task<bool> HoldsUpdatesAsync(NpgsqlConnection connection, string section, CancellationToken cancellationToken)
    {
        // Not to_regclass: it fails on a schema the account may not use, as the public one of the database the apps share is.
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = @section AND tablename = @table)", connection);
        command.Parameters.AddWithValue("section", section);
        command.Parameters.AddWithValue("table", UpdatesTable);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Whether <paramref name="section"/> has any table.</summary>
    internal static async Task<bool> HoldsTablesAsync(NpgsqlConnection connection, string section, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = @section)", connection);
        command.Parameters.AddWithValue("section", section);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>A name as an identifier: one can't be a parameter where a statement names a schema or a database.</summary>
    internal static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
