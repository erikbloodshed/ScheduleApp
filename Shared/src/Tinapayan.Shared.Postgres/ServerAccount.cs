using System.Net.Sockets;
using System.Security.Cryptography;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// <see cref="IServerAccount"/> on the server and role the app's connection string names, its password kept in the
/// password file the connection string names, or else the one Npgsql reads by default (<see cref="PasswordFile"/>). It
/// signs in to the server's own postgres database, which every PostgreSQL has, so it works before the app's database is
/// there. A new role gets what scripts/Setup-Database.ps1 gives it: LOGIN and CREATEDB (the app makes its own database,
/// and a restore makes one), and a random password of letters and digits, which no one needs to type.
/// </summary>
/// <param name="app">The app's name, as its messages and the server's list of connections say it.</param>
/// <param name="superuser">The account that makes the role: PostgreSQL's postgres, unless a test says otherwise.</param>
public sealed class ServerAccount(string connectionString, string app, string superuser = "postgres") : IServerAccount
{
    public const string WrongSuperuserPasswordText =
        "That isn't the password of PostgreSQL's postgres account. It's the one chosen when PostgreSQL was installed on this PC.";

    private const string PasswordCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    private readonly NpgsqlConnectionStringBuilder _app = new(connectionString);

    public string Role => _app.Username ?? string.Empty;

    public string Server => $"{_app.Host}, port {_app.Port}";

    public string? OtherPc => ServerConnections.OtherPcOf(_app);

    private string PassFile => _app.Passfile ?? PasswordFile.DefaultPath();

    public async Task<ServerAccess> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(Role, password: null, cancellationToken);
            return ServerAccess.Ready;
        }
        catch (NpgsqlException e) when (IsUnanswered(e))
        {
            return ServerAccess.NotAnswering;
        }
        catch (PostgresException e) when (OtherPc is not null && e.SqlState == PostgresErrorCodes.InvalidAuthorizationSpecification)
        {
            // Its pg_hba.conf has no line for the app's role from here. A wrong password has a code of its own.
            return ServerAccess.NotLetIn;
        }
        catch (PostgresException e) when (IsSignInRefused(e))
        {
            return ServerAccess.NoAccount;
        }

        // Npgsql's "No password has been provided": it never asked the server, so the exception has no code of its own.
        catch (NpgsqlException e) when (e is not PostgresException && !HasPassword())
        {
            return ServerAccess.NoAccount;
        }

        // Npgsql's "SSL connection requested. No SSL enabled connection from this host is configured.": setup there turns it on.
        catch (NpgsqlException e) when (e is not PostgresException && OtherPc is not null)
        {
            return ServerAccess.NotLetIn;
        }
    }

    public async Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken)
    {
        NpgsqlConnection admin;
        try
        {
            admin = await OpenAsync(superuser, superuserPassword, cancellationToken);
        }
        catch (PostgresException e) when (IsSignInRefused(e))
        {
            throw new BusinessRuleException(WrongSuperuserPasswordText);
        }

        var password = RandomNumberGenerator.GetString(PasswordCharacters, 32);
        await using (admin)
        {
            await using var exists = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = $1)", admin)
            {
                Parameters = { new() { Value = Role } },
            };
            if ((bool)(await exists.ExecuteScalarAsync(cancellationToken))!)
            {
                return AccountSetUp.AlreadyThere;
            }

            // A role can't be a parameter: it's quoted as a name, and the password is letters and digits.
            await using var create = new NpgsqlCommand($"CREATE ROLE {QuotedRole} LOGIN CREATEDB PASSWORD '{password}'", admin);
            try
            {
                await create.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.DuplicateObject)
            {
                // Made by another Windows user's setup since the look above.
                return AccountSetUp.AlreadyThere;
            }
        }

        Keep(password);
        return AccountSetUp.Created;
    }

    public async Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(Role, rolePassword, cancellationToken);
        }
        catch (PostgresException e) when (IsSignInRefused(e))
        {
            throw new BusinessRuleException($"That isn't the password of {app}'s PostgreSQL account, {Role}.");
        }

        Keep(rolePassword);
    }

    private string QuotedRole => "\"" + Role.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private void Keep(string password) => PasswordFile.Keep(PassFile, _app.Host ?? "localhost", _app.Port, Role, password);

    /// <summary>A password for the role the connection would use: its own, the environment's, or a line in the password file.</summary>
    private bool HasPassword() =>
        !string.IsNullOrEmpty(_app.Password)
        || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PGPASSWORD"))
        || PasswordFile.Find(PassFile, _app.Host ?? "localhost", _app.Port, "postgres", Role) is not null;

    /// <summary>
    /// A connection to the server's postgres database as <paramref name="user"/>, with <paramref name="password"/>, or
    /// with the password the app's would use when it's null. Never pooled: each is a check of its own. A connection the
    /// server reset is tried again, up to <see cref="Tries"/> in all: PostgreSQL on Windows can close one before the client
    /// has read what it sent, so on a busy server a refused password came as a reset, which read as no server (6 of 800
    /// wrong-password sign-ins, 32 at a time, on the developer's PC; none of 300 one at a time). A server that isn't there
    /// refuses the connection or doesn't answer in time, which isn't tried again.
    /// </summary>
    private async Task<NpgsqlConnection> OpenAsync(string user, string? password, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_app.ConnectionString)
        {
            Database = "postgres",
            Username = user,
            Pooling = false,
            Timeout = 10,
            ApplicationName = $"{app} setup",
        };
        if (password is not null)
        {
            builder.Password = password;
        }

        for (var attempt = 1; ; attempt++)
        {
            var connection = new NpgsqlConnection(builder.ConnectionString);
            try
            {
                await connection.OpenAsync(cancellationToken);
                return connection;
            }
            catch (NpgsqlException e) when (attempt < Tries && IsReset(e))
            {
                await connection.DisposeAsync();
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }
    }

    /// <summary>How many times a connection is tried when the server resets it (see <see cref="OpenAsync"/>).</summary>
    public const int Tries = 3;

    /// <summary>The server took the connection, then reset it.</summary>
    private static bool IsReset(NpgsqlException e) =>
        e is not PostgresException
        && e.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset }
            or IOException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionReset } };

    /// <summary>Nothing answered: the server isn't there, or isn't running, or didn't answer in time.</summary>
    private static bool IsUnanswered(NpgsqlException e) =>
        e is not PostgresException && e.InnerException is SocketException or IOException or TimeoutException;

    /// <summary>
    /// The server wouldn't let the account in (class 28: a wrong password, or a role that isn't there, which a server
    /// asking for passwords reports the same way).
    /// </summary>
    private static bool IsSignInRefused(PostgresException e) => e.SqlState.StartsWith("28", StringComparison.Ordinal);
}
