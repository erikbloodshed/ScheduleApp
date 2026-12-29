using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Windows;
using TUnit.Core.Interfaces;

namespace Tinapayan.Shared.Testing.Setup;

/// <summary>
/// A PostgreSQL server of the tests' own, for what setup does as postgres: made in the temp folder by PostgreSQL 19's own
/// initdb, on a port nothing listens on, with a password of its own, reached from this PC alone, and gone with its folder
/// after. The developer's server, its databases and its roles are never touched, nor its postgres password used.
/// </summary>
public sealed class ScratchPostgres : IAsyncInitializer, IAsyncDisposable
{
    private const string Bin = @"C:\Program Files\PostgreSQL\19\bin";

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayan-scratch-postgres", Guid.NewGuid().ToString("N"));
    private int port;

    /// <summary>postgres's password on it, and every role's the tests make.</summary>
    public string Password { get; } = PasswordGenerator.New();

    /// <summary>Its data folder: its settings, and who it lets in.</summary>
    public string Data => Path.Combine(root, "data");

    private string PassFile => Path.Combine(root, "pgpass.conf");

    /// <summary>The server signed in to as <paramref name="role"/>.</summary>
    public PostgresTarget As(string role) => new(Bin, port, role, PassFile);

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(root);
        using (var free = new TcpListener(IPAddress.Loopback, 0))
        {
            free.Start();
            port = ((IPEndPoint)free.LocalEndpoint).Port;
        }

        var passwordFile = Path.Combine(root, "password.txt");
        await File.WriteAllTextAsync(passwordFile, Password);
        await File.WriteAllTextAsync(PassFile, $"localhost:{port.ToString(CultureInfo.InvariantCulture)}:*:*:{Password}\n");
        await RunAsync("initdb", "--pgdata", Data, "--username", "postgres", "--pwfile", passwordFile, "--auth", "scram-sha-256",
            "--encoding", "UTF8", "--no-locale", "--no-sync");
        await RunAsync("pg_ctl", "start", "--wait", "--pgdata", Data, "--log", Path.Combine(root, "server.log"),
            "--options", $"-p {port.ToString(CultureInfo.InvariantCulture)} -c listen_addresses=localhost,127.0.0.2 -c fsync=off");
    }

    public async ValueTask DisposeAsync()
    {
        if (File.Exists(Path.Combine(Data, "postmaster.pid")))
        {
            await RunAsync("pg_ctl", "stop", "--wait", "--mode", "immediate", "--pgdata", Data);
        }

        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception left) when (left is IOException or UnauthorizedAccessException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }

    // What it says isn't read: the server pg_ctl starts would hold the pipe open for as long as it runs.
    private static async Task RunAsync(string tool, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Bin, tool + ".exe"), arguments) { UseShellExecute = false, CreateNoWindow = true })!;
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"{tool} ended with {process.ExitCode.ToString(CultureInfo.InvariantCulture)}.");
        }
    }
}
