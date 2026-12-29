using System.Globalization;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Postgres;

/// <summary><see cref="IDatabaseInfo"/> of the database a connection string names, asked over a connection of its own.</summary>
/// <param name="section">The app's section of it.</param>
public sealed class DatabaseInfo(string connectionString, string section) : IDatabaseInfo
{
    // Not pooled: it's asked once each time About is opened, and a connection left waiting would hold up a restore.
    private readonly NpgsqlConnectionStringBuilder _connection = new(ServerConnections.Named(connectionString)) { Pooling = false };

    public DatabasePlace Place => new(
        _connection.Database ?? string.Empty,
        section,
        string.Create(CultureInfo.InvariantCulture, $"{ServerConnections.OtherPcOf(_connection) ?? Environment.MachineName}, port {_connection.Port}"));

    public async Task<string> ReadServerVersionAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(_connection.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection.ServerVersion;
    }
}
