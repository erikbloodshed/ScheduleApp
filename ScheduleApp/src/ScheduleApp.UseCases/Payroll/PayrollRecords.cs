using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.UseCases.Payroll;

public sealed record PayrollRequest(DateOnly From, DateOnly To, IReadOnlyList<int> Pins);

/// <summary>One employee's pay for a period, with the days it's worked out from.</summary>
public sealed record Payslip(PayrollResult Result, IReadOnlyList<AttendanceSummary> Days);

/// <summary>
/// An entered line. A type with a single amount has one a period, so its Id isn't asked; an itemised one's is 0 for a new
/// line.
/// </summary>
/// <param name="Key">A new itemised line's (docs/adr/0021); null otherwise.</param>
/// <param name="Description">What an itemised line is for; a single amount's is its type.</param>
public sealed record PayrollLineRequest(
    Guid? Key, int Id, int Pin, DateOnly From, DateOnly To, PayrollAdjustmentType Type, decimal Amount, string? Description);

/// <summary>Whether a period's undertime is left out of the deductions.</summary>
public sealed record UndertimeRequest(int Pin, DateOnly From, DateOnly To, bool IsLeftOut);

/// <summary>A payroll group: a period and who's paid in it.</summary>
public sealed record PayrollGroup(int Id, string Label, DateOnly From, DateOnly To, DateTime CreatedAt, string CreatedBy, IReadOnlyList<int> Pins);

/// <param name="Key">The new group's (docs/adr/0021).</param>
public sealed record PayrollGroupRequest(Guid? Key, string Label, DateOnly From, DateOnly To, IReadOnlyList<int> Pins);

public sealed record PayrollGroupMembers(IReadOnlyList<int> Pins);
