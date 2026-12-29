using ScheduleApp.Setup.Servers;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Windows;

namespace ScheduleApp.Setup;

/// <summary>
/// What's on this PC, read before setup asks anything (docs/adr/0026): what every app's setup reads, and what an earlier
/// setup left of ScheduleApp Server in the registry and in its settings.
/// </summary>
public static class MachineReader
{
    public static Machine Read(InstallIdentity identity, string setupVersion, WindowsPorts ports)
    {
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var settings = machine.OpenSubKey(identity.RegistryKey);
        var server = ServerSettings.In(identity);
        return new Machine(Tinapayan.Shared.Setup.Windows.MachineReader.Read(identity, setupVersion, ports))
        {
            ServerConfigured = settings?.GetValue("ServerConfigured") is 1 or "1",
            DatabaseName = server.Database,
            ClockPort = server.ClockPort,
            ServerAddress = settings?.GetValue("ServerAddress") as string,
            ServerFingerprint = settings?.GetValue("ServerFingerprint") as string,
            ComputerName = Environment.MachineName,
        };
    }
}
