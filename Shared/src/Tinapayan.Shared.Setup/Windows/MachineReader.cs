using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// What's on this PC, read before setup asks anything (the repository's docs/adr/0003): the app as this setup or the MSI installed it,
/// the app's API's service and whether it's set up, the database installed, whether the Windows user installing has the
/// app's role's password, PostgreSQL 19, the .NET runtimes and WebView2.
/// </summary>
public static class MachineReader
{
    /// <summary>The install's registry value with the database the app and the app's API open (the MSI's, and setup's).</summary>
    public const string DatabaseNameValue = "DatabaseName";

    /// <summary>The one with the PC that database is on (the MSI's, and setup's), where it's another.</summary>
    public const string DatabaseServerValue = "DatabaseServer";

    /// <summary>PostgreSQL 19's Windows service, as its installer names it.</summary>
    public const string PostgresService = "postgresql-x64-19";

    private const string WebView2Client = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    public static Machine Read(InstallIdentity identity, string setupVersion, WindowsPorts ports)
    {
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var user = RegistryPlaces.Base(RegistryRoot.CurrentUser);
        using var settings = machine.OpenSubKey(identity.RegistryKey);
        using var uninstall = machine.OpenSubKey(identity.UninstallKey);
        using var postgres = machine.OpenSubKey(@"SOFTWARE\PostgreSQL\Installations\" + PostgresService);
        using var postgresService = machine.OpenSubKey(@"SOFTWARE\PostgreSQL\Services\" + PostgresService);

        var names = NamesOfThisPc();
        var setupInstalled = uninstall?.GetValue(identity.SetupMarker) is not null;
        var msi = identity.IsShop && !setupInstalled ? ports.Installer.Installed(identity.App.MsiUpgradeCode) : null;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        // PostgreSQL's installer records its folder for its command-line tools alone too: the server is there where its program is.
        var installed = postgres?.GetValue("Base Directory") as string is { Length: > 0 } recorded ? recorded : Path.Combine(programFiles, "PostgreSQL", "19");
        var postgresFolder = postgres is not null && File.Exists(Path.Combine(installed, "bin", "postgres.exe")) ? installed : null;
        var hba = DataFile(postgres, "pg_hba.conf");
        return new Machine
        {
            SetupVersion = setupVersion,
            OtherNames = names,
            InstalledVersion = setupInstalled ? uninstall!.GetValue("DisplayVersion") as string : msi?.Version,
            SetupInstalled = setupInstalled,
            MsiProductCode = msi?.ProductCode,
            HasApi = identity.App.Service is not null && ports.Services.Query(identity.ServiceName) is not null,
            ApiConfigured = identity.App.Api is { } api && ApiSettings.IsConfigured(api, identity.ServiceDataFolder),
            DatabaseName = settings?.GetValue(DatabaseNameValue) as string is { Length: > 0 } database ? database : null,
            RolePasswordKnown = AppRole.IsKnownIn(identity.App.Role, AppRole.UserPassFile),
            PostgresPasswordKept = KeptPassword.IsKept(identity.App),
            DatabaseServer = settings?.GetValue(DatabaseServerValue) as string is { } server && !OtherPcRules.IsThisPc(server, names) ? server.Trim() : null,
            LetsOtherPcsIn = NetworkAccessRules.LetsIn(hba, identity.App.Role),
            LetsOtherPcsInByScript = NetworkAccessRules.LetsInByScript(hba, identity.App.Role),
            PostgresFolder = postgresFolder,
            PostgresToolsFolder = File.Exists(Path.Combine(installed, "bin", "psql.exe")) && File.Exists(Path.Combine(installed, "bin", "pg_restore.exe")) ? installed : null,
            PostgresPort = PostgresPortRules.ListeningPort(DataFile(postgres, "postmaster.pid"), DataFile(postgres, "postgresql.auto.conf"),
                DataFile(postgres, "postgresql.conf"), PortOf(postgresService?.GetValue("Port"))),
            PostgresDataLeft = postgresFolder is null && Directory.Exists(Path.Combine(programFiles, "PostgreSQL", "19", "data")),
            DotNetRuntime = HasSharedFramework(programFiles, "Microsoft.NETCore.App"),
            AspNetCoreRuntime = HasSharedFramework(programFiles, "Microsoft.AspNetCore.App"),
            WebView2 = HasWebView2(machine, @"SOFTWARE\WOW6432Node\" + WebView2Client) || HasWebView2(user, @"Software\" + WebView2Client),
        };
    }

    // What the shop's other PCs, and whoever installs, may call this one: its name, alone and in full, and its addresses.
    private static List<string> NamesOfThisPc()
    {
        var name = Environment.MachineName;
        var domain = IPGlobalProperties.GetIPGlobalProperties().DomainName;
        return
        [
            name, $"{name}.local", .. domain.Length > 0 ? [$"{name}.{domain}"] : Array.Empty<string>(),
            .. NetworkInterface.GetAllNetworkInterfaces().SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses).Select(address => address.Address.ToString()),
        ];
    }

    // A file of PostgreSQL 19's data folder (its installation's Data Directory), or null where there's none or it can't be
    // read; read while the server may have it open.
    private static string? DataFile(RegistryKey? installation, string name)
    {
        if (installation?.GetValue("Data Directory") is not string { Length: > 0 } data)
        {
            return null;
        }

        try
        {
            using var file = new FileStream(Path.Combine(data, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int? PortOf(object? value) => value switch
    {
        int port => port,
        string text when int.TryParse(text, out var port) => port,
        _ => null,
    };

    // .NET 11's runtime of that name, as its installer puts it: a version folder under Program Files\dotnet\shared.
    private static bool HasSharedFramework(string programFiles, string name)
    {
        var folder = Path.Combine(programFiles, "dotnet", "shared", name);
        return Directory.Exists(folder) && Directory.EnumerateDirectories(folder, "11.*").Any();
    }

    private static bool HasWebView2(RegistryKey root, string path)
    {
        using var key = root.OpenSubKey(path);
        return key?.GetValue("pv") is string version && version.Length > 0 && version != "0.0.0.0";
    }
}
