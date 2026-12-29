using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.UseCases.Attendance;

/// <param name="Pins">Whose; null for everyone's, and the punches under an ID that's nobody's.</param>
public sealed record AttendanceRequest(DateOnly From, DateOnly To, IReadOnlyList<int>? Pins = null);

/// <summary>One employee's scheduled day with its punches, for the pairing's editor.</summary>
/// <param name="Punches">Every punch near the day, by time: those outside <paramref name="Windows"/> are shown and not counted.</param>
/// <param name="Windows">Where a punch counts as this day's, the neighbouring days having had their share.</param>
/// <param name="ShownFrom">Where the shown punches start; a time typed in is put on the date that's within them.</param>
/// <param name="Places">The pairing set by hand; null when they're paired by time.</param>
/// <param name="Status">What the day comes to as it's saved now.</param>
/// <param name="Policy">What the editor works a changed pairing out with.</param>
public sealed record PunchDay(
    int Pin,
    string EmployeeName,
    ScheduleDay Day,
    IReadOnlyList<AttendanceLog> Punches,
    IReadOnlyList<PunchWindow> Windows,
    DateTime ShownFrom,
    DateTime ShownTo,
    IReadOnlyList<PunchPlace>? Places,
    PunchStatus Status,
    AttendancePolicy Policy);

/// <summary>Where a punch is in a pairing: which stretch of work, from 0, and which end of it.</summary>
public sealed record PunchPlace(int PunchId, bool IsManualPunch, int SegmentIndex, PairingRole Role);

/// <summary>The pairing of one employee's flexible day.</summary>
public sealed record PairingSaveRequest(int Pin, DateOnly Date, IReadOnlyList<PunchPlace> Places);

/// <summary>A punch typed in.</summary>
/// <param name="Key">A new entry's (docs/adr/0021); null for a saved one.</param>
/// <param name="Id">0 for a new one.</param>
/// <param name="Reason">Blank for what it is, a clock-in or a clock-out.</param>
public sealed record ManualEntryRequest(Guid? Key, int Id, int Pin, DateTime Timestamp, int PunchType, string? Reason);

/// <summary>A row of a manual entry workbook; <paramref name="EnteredBy"/> is null for whoever brings it in.</summary>
public sealed record ManualEntryImportRow(int Pin, DateTime Timestamp, int PunchType, string Reason, string? EnteredBy);

public sealed record ManualEntryImportRequest(IReadOnlyList<ManualEntryImportRow> Rows);

/// <summary>A line of the file a punch clock writes to a USB stick.</summary>
public sealed record PunchFileLine(int Pin, DateTime Timestamp, int PunchType);

public sealed record PunchImportRequest(IReadOnlyList<PunchFileLine> Lines);

/// <summary>How many there were, and how many weren't here yet.</summary>
public sealed record ImportCount(int Total, int Added);
