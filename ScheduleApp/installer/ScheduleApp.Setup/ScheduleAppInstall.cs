using Tinapayan.Shared.Setup;

namespace ScheduleApp.Setup;

/// <summary>
/// ScheduleApp as its setup installs it (docs/adr/0026): its names, and ScheduleApp Server's, which are the shop's installs'
/// for good: a new one would leave the old behind on its PCs.
/// </summary>
public static class ScheduleAppInstall
{
    public static AppDescription Description { get; } = new()
    {
        Name = "ScheduleApp",
        Accent = (136, 57, 239),
        About = "Schedules, attendance and payroll.",
        Exe = "ScheduleApp.Maui.exe",
        Role = "scheduleapp",

        // A database of its own, which no other app of the shop's is in (docs/adr/0008): no EarlierDatabase.
        Database = "scheduleapp",
        Section = "schedule",
        Keeps = "schedules, attendance and payrolls",

        // No MSI ever installed it, so Windows Installer is asked for none.
        MsiUpgradeCode = "",
        EarlierPasswordPlaces = ["TinapayanMMS", "TinapayanRMS"],

        // ScheduleApp Server: HTTPS on 5294 (TCP), and setup's question on the same port (UDP). A test copy's is 5299: the
        // shop's other apps' and their test copies' are 5290 to 5298.
        Service = new ServiceDescription
        {
            Title = "Server",
            ServiceName = "ScheduleAppServer",
            Port = 5294,
            TestPort = 5299,
            Folder = "Server",
            Exe = "ScheduleApp.Server.exe",
        },
    };

    /// <summary>The shop's ScheduleApp: Program Files\ScheduleApp, the service ScheduleAppServer on port 5294.</summary>
    public static InstallIdentity Shop { get; } = InstallIdentity.Shop(Description);

    /// <summary>
    /// A test copy of the server, named <paramref name="name"/> (letters and digits): Program Files\ScheduleApp-Test, the
    /// service ScheduleAppServerTest on port 5299, and a role and database of its own, both scheduleapp_setuptest.
    /// </summary>
    public static InstallIdentity ForTest(string name) => InstallIdentity.ForTest(Description, name);

    extension(InstallIdentity identity)
    {
        /// <summary>
        /// The role ScheduleApp Server reaches its database as: the shop's scheduleapp; a test copy's its own, named as its
        /// database, so nothing setup does to a test copy's role (made, given a new password, dropped) reaches the shop's.
        /// </summary>
        public string ServerRole => identity.IsShop ? identity.App.Role : identity.Database;

        /// <summary>ScheduleApp Server's backups, each the whole of its data.</summary>
        public string BackupsFolder => Path.Combine(identity.DataRoot, "Backups");

        /// <summary>The firewall rule for setup's question on the shop's other PCs (UDP).</summary>
        public string DiscoveryFirewallRule => $"{identity.FirewallRule} (setup finding it)";

        /// <summary>The firewall rule for the punch clocks' port (docs/adr/0018).</summary>
        public string ClocksFirewallRule => $"{identity.FirewallRule} (punch clocks)";
    }
}
