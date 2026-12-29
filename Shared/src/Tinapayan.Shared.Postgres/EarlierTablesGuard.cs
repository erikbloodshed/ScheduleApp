using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// Stops <c>dotnet ef database update</c> on a database whose tables are still where an app kept them before it had a
/// section (<see cref="DatabaseSections.Earlier"/>): EF Core would make the section beside them, empty and up to date, and
/// the app would open with nothing in it. The app takes such a database in as it opens it, after a backup. For the
/// design-time DbContext alone.
/// </summary>
public sealed class EarlierTablesGuard : DbConnectionInterceptor
{
    public const string NotTakenInText =
        "This database is from before the app's tables had a section of their own. Open it with the app once, which backs it up and moves them, then run this again.";

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Asked(connection);
        Refuse((bool)command.ExecuteScalar()!);
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = Asked(connection);
        Refuse((bool)(await command.ExecuteScalarAsync(cancellationToken))!);
    }

    private static NpgsqlCommand Asked(DbConnection connection)
    {
        var command = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = @section AND tablename = @table)", (NpgsqlConnection)connection);
        command.Parameters.AddWithValue("section", DatabaseSections.Earlier);
        command.Parameters.AddWithValue("table", DatabaseSections.UpdatesTable);
        return command;
    }

    private static void Refuse(bool holdsEarlierTables)
    {
        if (holdsEarlierTables)
        {
            throw new InvalidOperationException(NotTakenInText);
        }
    }
}
