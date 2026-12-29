namespace ScheduleApp.Setup;

/// <summary>What the PC is to ScheduleApp (docs/adr/0002, 0026): one PC in the shop holds ScheduleApp Server and the database.</summary>
public enum PcRole
{
    /// <summary>The app only, reaching ScheduleApp Server on another PC.</summary>
    Workstation,

    /// <summary>The app, ScheduleApp Server as a Windows service, and PostgreSQL 19 with the shop's database.</summary>
    Server,
}
