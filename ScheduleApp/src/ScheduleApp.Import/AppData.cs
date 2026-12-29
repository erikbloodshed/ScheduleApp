using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Import;

/// <summary>Everything that's brought over, as rows on their own: no row holds another.</summary>
internal sealed record AppData
{
    public required IReadOnlyList<Department> Departments { get; init; }

    public required IReadOnlyList<Employee> Employees { get; init; }

    public required IReadOnlyList<Holiday> Holidays { get; init; }

    public required IReadOnlyList<ScheduleEntry> ScheduleEntries { get; init; }

    public required IReadOnlyList<FlexibleSegment> FlexibleSegments { get; init; }

    public required IReadOnlyList<AttendanceLog> Punches { get; init; }

    public required IReadOnlyList<ManualAttendanceLog> ManualEntries { get; init; }

    public required IReadOnlyList<DayPunchPairing> Pairings { get; init; }

    public required IReadOnlyList<DayPunchPairingSlot> PairingSlots { get; init; }

    public required IReadOnlyList<PayrollRun> PayrollGroups { get; init; }

    public required IReadOnlyList<PayrollRunEmployee> PayrollGroupEmployees { get; init; }

    public required IReadOnlyList<PayrollAdjustment> PayrollLines { get; init; }

    public required IReadOnlyList<PayrollUndertimeWaiver> UndertimeWaivers { get; init; }

    /// <summary>Each table's name to tell, and its rows.</summary>
    public IEnumerable<(string Name, IReadOnlyList<object> Rows)> Tables =>
    [
        ("Departments", Departments),
        ("Employees", Employees),
        ("Holidays", Holidays),
        ("Scheduled days", ScheduleEntries),
        ("Split shift windows", FlexibleSegments),
        ("Punches", Punches),
        ("Manual entries", ManualEntries),
        ("Pairings by hand", Pairings),
        ("Pairing slots", PairingSlots),
        ("Payroll groups", PayrollGroups),
        ("Payroll group employees", PayrollGroupEmployees),
        ("Payroll lines", PayrollLines),
        ("Undertime left out", UndertimeWaivers),
    ];
}

/// <summary>The settings every PC shares, which the earlier app kept in each PC's appsettings.json.</summary>
internal sealed record AppSettings(AttendancePolicy Attendance, PayrollPolicy Payroll, PunchClockSettings PunchClock);
