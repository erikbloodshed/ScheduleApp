namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// What setup changes that needs an administrator and leaves the PC changed (the repository's docs/adr/0003): Windows services, firewall
/// rules, Windows Installer, and the programs setup runs (psql, msiexec, the app's --update-database). Setup has the real
/// ones (<see cref="Real"/>); Setup.Tests fakes the first three, as ADR 0006 lets it, and runs programs for real.
/// </summary>
public sealed record WindowsPorts(IServiceManager Services, IFirewall Firewall, IWindowsInstaller Installer, IProgramRunner Programs)
{
    public static WindowsPorts Real { get; } = new(new Win32Services(), new NetshFirewall(new ProcessRunner()), new MsiInstaller(new ProcessRunner()), new ProcessRunner());
}

/// <summary>A Windows service as setup sets it: run by its own virtual account, started with Windows.</summary>
/// <param name="CommandLine">The executable, quoted, and any arguments (a test copy's data folder).</param>
/// <param name="Account">The account it runs as: NT SERVICE\&lt;its name&gt;.</param>
public sealed record ServiceConfig(string Name, string DisplayName, string Description, string CommandLine, string Account, bool StartsWithWindows);

public enum ServiceState
{
    Missing,
    Stopped,
    Running,

    /// <summary>Starting or stopping.</summary>
    Changing,
}

public interface IServiceManager
{
    /// <summary>The service as it's set, or null when there's none of that name.</summary>
    ServiceConfig? Query(string name);

    ServiceState State(string name);

    /// <summary>Made, starting with Windows, started again a minute after it stops on a failure.</summary>
    void Create(ServiceConfig config);

    void Configure(ServiceConfig config);

    void Delete(string name);

    /// <summary>Started, and waited for until it runs; it stopping instead is a failure, in words.</summary>
    Task StartAsync(string name, CancellationToken ct);

    Task StopAsync(string name, CancellationToken ct);
}

/// <summary>A Windows Firewall rule as setup makes it: in, on a port, from the local subnet, on private networks.</summary>
public sealed record FirewallRule(string Name, string Protocol, int Port, string Description);

public interface IFirewall
{
    Task<bool> ExistsAsync(string name, CancellationToken ct);

    Task AddAsync(FirewallRule rule, CancellationToken ct);

    Task RemoveAsync(string name, CancellationToken ct);
}

/// <summary>An MSI installed on the PC: its product code and version, Windows' copy of it, and its features installed.</summary>
public sealed record MsiProduct(string ProductCode, string Version, string? CachedPackage, IReadOnlyList<string> Features);

public interface IWindowsInstaller
{
    /// <summary>The product installed with the upgrade code, or null.</summary>
    MsiProduct? Installed(string upgradeCode);

    Task UninstallAsync(string productCode, CancellationToken ct);

    /// <summary>An MSI installed with nothing to ask, its features and properties given.</summary>
    Task InstallAsync(string package, IReadOnlyList<string> features, IReadOnlyDictionary<string, string> properties, CancellationToken ct);
}

/// <summary>What a program said and how it ended.</summary>
public sealed record ProgramResult(int ExitCode, string Output, string Errors)
{
    /// <summary>What went wrong, in its own words: its errors, or else its last lines.</summary>
    public string Said => (Errors.Trim().Length > 0 ? Errors : Output).Trim();
}

public interface IProgramRunner
{
    /// <summary>
    /// Runs a program with no window and no console of its own (so a Ctrl+C in setup's never reaches it), each line it
    /// writes passed to <paramref name="lines"/> as it comes.
    /// </summary>
    Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
        IProgress<string>? lines, CancellationToken ct);
}
