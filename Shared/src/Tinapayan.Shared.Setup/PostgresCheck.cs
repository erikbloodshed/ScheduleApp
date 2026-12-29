using System.Diagnostics;
using System.Globalization;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup;

/// <summary>What checking a typed postgres password found.</summary>
/// <param name="Problem">Why it wasn't taken, in words; null when it was.</param>
/// <param name="Refused">PostgreSQL answered, and refused the password: another one is wanted.</param>
public sealed record PostgresCheckResult(string? Problem, bool Refused = false)
{
    public bool Right => Problem is null;
}

/// <summary>
/// Checks the postgres account's password against the PostgreSQL 19 on this PC as it's typed (the repository's docs/adr/0003), with its
/// own psql, on the port the app reaches it on (<see cref="PostgresPortRules.Default"/>). The password goes to psql in
/// its environment (PGPASSWORD), never on a command line.
/// </summary>
public static class PostgresCheck
{
    private const int Version19 = 190000;
    private const int Version20 = 200000;

    public static async Task<PostgresCheckResult> CheckAsync(string postgresFolder, string password, CancellationToken ct)
    {
        var psql = Path.Combine(postgresFolder, "bin", "psql.exe");
        if (!File.Exists(psql))
        {
            return new PostgresCheckResult($"PostgreSQL 19's psql isn't at {psql}. Repair PostgreSQL 19, then run setup again.");
        }

        var (exitCode, output, errors) = await RunAsync(new PostgresTarget(Path.GetDirectoryName(psql)!, PostgresPortRules.Default, "postgres", ""), "postgres",
            "SHOW server_version_num", password, ct).ConfigureAwait(false);
        if (exitCode == 0 && int.TryParse(output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
        {
            return version is >= Version19 and < Version20
                ? new PostgresCheckResult(null)
                : new PostgresCheckResult($"The PostgreSQL on port {PostgresPortRules.Default} isn't PostgreSQL 19, which the app needs there.");
        }

        // PostgreSQL answered and refused: in English, or in the words of the language it was installed in.
        return errors.Contains("password authentication failed", StringComparison.OrdinalIgnoreCase) || errors.Contains("FATAL", StringComparison.Ordinal)
            ? new PostgresCheckResult("PostgreSQL refused that password. It's the one chosen for the postgres account when PostgreSQL was installed.", Refused: true)
            : new PostgresCheckResult("PostgreSQL 19 didn't answer on this PC. Check its service, postgresql-x64-19, is running (Windows' Services), then try again.");
    }

    /// <summary>
    /// Checks the app's role into <paramref name="database"/> on another PC (the repository's docs/adr/0005), as the app
    /// will: encrypted, with <paramref name="password"/>; and that the app's section is there.
    /// </summary>
    /// <param name="server">The PC, and psql's folder here; its role is the app's.</param>
    public static async Task<PostgresCheckResult> CheckOtherPcAsync(PostgresTarget server, AppDescription app, string database, string password, CancellationToken ct)
    {
        var sql = $"SELECT count(*) FROM pg_namespace WHERE nspname = '{app.Section}' AND nspowner = (SELECT oid FROM pg_roles WHERE rolname = current_user)";
        var (exitCode, output, errors) = await RunAsync(server, database, sql, password, ct).ConfigureAwait(false);

        // PostgreSQL on Windows can close a connection it refuses before psql has read why: asked again, it says.
        for (var tries = 1; tries < 5 && exitCode != 0 && errors.Contains("closed the connection unexpectedly", StringComparison.Ordinal); tries++)
        {
            (exitCode, output, errors) = await RunAsync(server, database, sql, password, ct).ConfigureAwait(false);
        }

        return exitCode != 0 ? OtherPcRules.Refusal(errors, app, server.Host, database)
            : output.Trim() == "1" ? new PostgresCheckResult(null)
            : OtherPcRules.NoSection(app, server.Host, database);
    }

    /// <summary>In pg_stat_activity, a session from another PC than the server's.</summary>
    internal const string FromAnotherPc = "NOT client_addr <<= '127.0.0.0/8' AND client_addr <> '::1'";

    /// <summary>
    /// The shop's other PCs the app is open on, by their addresses, as this PC's PostgreSQL sees them: what they save while
    /// setup works on the data could be lost. None where it can't be asked, or where the app there has nothing to ask just then.
    /// </summary>
    /// <param name="appRole">The app's role here, which sees its own sessions.</param>
    public static async Task<IReadOnlyList<string>> OpenOnAsync(PostgresTarget appRole, string password, CancellationToken ct)
    {
        var (exitCode, output, _) = await RunAsync(appRole, "postgres",
            $"SELECT DISTINCT host(client_addr) FROM pg_stat_activity WHERE usename = current_user AND {FromAnotherPc} ORDER BY 1", password, ct).ConfigureAwait(false);
        return exitCode == 0 ? output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
    }

    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(PostgresTarget target, string database, string sql, string password, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Path.Combine(target.Bin, "psql.exe"),
            ["-h", target.Host, "-p", target.Port.ToString(CultureInfo.InvariantCulture), "-U", target.Role, "-d", database, "--no-password", "--no-psqlrc", "-A", "-t", "-c", sql])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var (name, value) in target.Settings())
        {
            start.EnvironmentVariables[name] = value;
        }

        start.EnvironmentVariables["PGPASSWORD"] = password;
        start.EnvironmentVariables["PGCONNECT_TIMEOUT"] = "5";
        // psql's own messages in English, so a refusal reads the same on any Windows.
        start.EnvironmentVariables["LC_MESSAGES"] = "C";
        start.EnvironmentVariables.Remove("PGPASSFILE");

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Exited += (_, _) => exited.TrySetResult(true);
        process.Start();
        // Read to psql's end whatever happens: a cancel ends the wait below, not the reads.
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using (ct.Register(() => exited.TrySetCanceled()))
        {
            await exited.Task.ConfigureAwait(false);
        }

        return (process.ExitCode, await output.ConfigureAwait(false), await errors.ConfigureAwait(false));
    }
}
