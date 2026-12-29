using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup;

/// <summary>What setup asks of this PC as it decides what to do: Setup.Tests has a fake.</summary>
public interface ISetupHost
{
    /// <summary>Whether nothing on this PC listens on a TCP port.</summary>
    bool IsPortFree(int port);
}

/// <summary>Checks the postgres account's password against this PC's PostgreSQL 19 (<see cref="PostgresCheck"/>).</summary>
public interface IPostgresPasswordCheck
{
    Task<PostgresCheckResult> CheckAsync(string? postgresFolder, string password, CancellationToken ct);

    /// <summary>The app's role's password, against another PC's PostgreSQL, with the command-line tools here (<see cref="PostgresCheck.CheckOtherPcAsync"/>).</summary>
    Task<PostgresCheckResult> CheckOtherPcAsync(string toolsFolder, string server, AppDescription app, string database, string password, CancellationToken ct);
}

/// <summary>This PC's PostgreSQL, as setup reaches it.</summary>
public sealed class LocalPostgres : IPostgresPasswordCheck
{
    public Task<PostgresCheckResult> CheckAsync(string? postgresFolder, string password, CancellationToken ct) =>
        PostgresCheck.CheckAsync(postgresFolder ?? "", password, ct);

    public Task<PostgresCheckResult> CheckOtherPcAsync(string toolsFolder, string server, AppDescription app, string database, string password, CancellationToken ct) =>
        PostgresCheck.CheckOtherPcAsync(new PostgresTarget(Path.Combine(toolsFolder, "bin"), PostgresPortRules.Default, app.Role, "", server), app, database, password, ct);
}
