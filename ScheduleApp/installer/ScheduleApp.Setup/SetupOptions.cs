using Tinapayan.Shared.Setup.Terminal;

namespace ScheduleApp.Setup;

/// <summary>Setup's command line (docs/adr/0026): what every app's setup takes, and which PC of the shop's this one is.</summary>
internal sealed record SetupOptions : SetupCommandLine
{
    /// <summary>--server, or --workstation with the server's PC.</summary>
    public string? Role { get; init; }

    public string? ServerAddress { get; init; }

    public string? Fingerprint { get; init; }

    /// <summary>--clock-port, as typed.</summary>
    public string? ClockPort { get; init; }

    public UnattendedRequest Request => new(Uninstall, Repair, Role, ServerAddress, Fingerprint, PostgresPassword, ClockPort);

    public override string Usage => """
        ScheduleApp-Setup.exe                          Install, update, or change ScheduleApp on this PC, asking as it goes.
        ScheduleApp-Setup.exe --server --yes           The server's PC, asking nothing.
        ScheduleApp-Setup.exe --workstation <pc> [--fingerprint <fingerprint>] --yes
                                                       A workstation reaching ScheduleApp Server on <pc>, asking nothing.
          --postgres-password <password>               Where someone else installed PostgreSQL 19 and no setup kept its password.
          --clock-port <port>                          The server's PC: the port the punch clocks send to, 0 for none.
        ScheduleApp-Setup.exe --repair | --uninstall [--yes]
        ScheduleApp-Setup.exe --layout <folder>        Copy setup and every prerequisite into a folder, for a PC with no internet.
        Exit codes: 0 done, 3010 done and Windows wants a restart, 1602 cancelled, 1603 failed (and put back as it was).
        The log of each run is in %ProgramData%\ScheduleApp\Setup\Logs.
        """;

    public static SetupOptions Parse(IReadOnlyList<string> args, out string? problem) =>
        Parse(new SetupOptions { App = ScheduleAppInstall.Description }, args, out problem);

    protected override IReadOnlyList<string> OwnValued => ["--workstation", "--fingerprint", "--clock-port"];

    protected override SetupCommandLine? WithOwn(string flag) =>
        string.Equals(flag, "--server", StringComparison.OrdinalIgnoreCase) ? this with { Role = "server" } : null;

    protected override SetupCommandLine WithOwn(string flag, string value) =>
        string.Equals(flag, "--workstation", StringComparison.OrdinalIgnoreCase)
            ? this with { Role = "workstation", ServerAddress = value }
            : string.Equals(flag, "--clock-port", StringComparison.OrdinalIgnoreCase) ? this with { ClockPort = value }
            : this with { Fingerprint = value };
}
