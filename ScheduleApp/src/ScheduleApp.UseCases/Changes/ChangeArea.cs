namespace ScheduleApp.UseCases.Changes;

/// <summary>
/// What kind of record changed (docs/adr/0005-live-changes-over-signalr.md): each screen reloads on the areas it shows.
/// Within /api/v1 an area is added, never renamed or removed.
/// </summary>
public enum ChangeArea
{
    Users,
    ServerSettings,

    /// <summary>The employees and their departments. The id is the employee's, or 0 for a department or several.</summary>
    Employees,

    /// <summary>The scheduled days. The id is the Employee ID, or 0 for several employees.</summary>
    Schedule,

    Holidays,

    /// <summary>The punches, the manual entries and the pairings. The id is the Employee ID, or 0 for several employees.</summary>
    Punches,

    /// <summary>The entered lines and the undertime left out. The id is the Employee ID.</summary>
    Payroll,

    PayrollGroups,

    /// <summary>The attendance, payroll and punch clock settings.</summary>
    Settings,

    /// <summary>A punch clock heard from, or a command sent to one. The id is 0.</summary>
    PunchClocks,
}
