using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.UseCases.Schedules;

/// <summary>What a scheduled day is, apart from whose and when. Each is <see cref="ScheduleEntry"/>'s of the same name.</summary>
public sealed record DayShape
{
    public ScheduleType ScheduleType { get; init; } = ScheduleType.Normal;
    public decimal? WorkTimeHours { get; init; }
    public TimeOnly? TimeIn { get; init; }
    public bool? IsPaidLeave { get; init; }
    public TimeOnly? RestrictedTimeIn { get; init; }
    public TimeOnly? RestrictedTimeOut { get; init; }

    /// <summary>A split shift's punching windows.</summary>
    public IReadOnlyList<DayWindow> Windows { get; init; } = [];

    public decimal? ClockInBufferBeforeHours { get; init; }
    public decimal? ClockInBufferAfterHours { get; init; }
    public decimal? ClockOutBufferBeforeHours { get; init; }
    public decimal? ClockOutBufferAfterHours { get; init; }
    public bool? OvertimeEligible { get; init; }
    public bool? NightDiffEligible { get; init; }
    public bool? ApplyOvertimeRatePercentage { get; init; }
    public decimal? OvertimeRatePercentage { get; init; }
    public decimal? NightDiffRatePercentage { get; init; }

    public static DayShape Of(ScheduleEntry e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new()
        {
            ScheduleType = e.ScheduleType,
            WorkTimeHours = e.WorkTimeHours,
            TimeIn = e.TimeIn,
            IsPaidLeave = e.IsPaidLeave,
            RestrictedTimeIn = e.RestrictedTimeIn,
            RestrictedTimeOut = e.RestrictedTimeOut,
            Windows = [.. e.FlexibleSegments.OrderBy(s => s.TimeIn).Select(s => new DayWindow(s.TimeIn, s.TimeOut, s.ClockInBufferHours, s.ClockOutBufferHours))],
            ClockInBufferBeforeHours = e.ClockInBufferBeforeHours,
            ClockInBufferAfterHours = e.ClockInBufferAfterHours,
            ClockOutBufferBeforeHours = e.ClockOutBufferBeforeHours,
            ClockOutBufferAfterHours = e.ClockOutBufferAfterHours,
            OvertimeEligible = e.OvertimeEligibleOverride,
            NightDiffEligible = e.NightDiffEligibleOverride,
            ApplyOvertimeRatePercentage = e.ApplyOvertimeRatePercentageOverride,
            OvertimeRatePercentage = e.OvertimeRatePercentageOverride,
            NightDiffRatePercentage = e.NightDiffRatePercentageOverride,
        };
    }

    /// <summary>As an entry, for the rules: the screens check and work out a day with the same ones the server does.</summary>
    public ScheduleEntry ToEntry(int pin = 0, DateOnly date = default) => new()
    {
        EmployeeId = pin,
        Date = date,
        ScheduleType = ScheduleType,
        WorkTimeHours = WorkTimeHours,
        TimeIn = TimeIn,
        IsPaidLeave = IsPaidLeave,
        RestrictedTimeIn = RestrictedTimeIn,
        RestrictedTimeOut = RestrictedTimeOut,
        FlexibleSegments = [.. Windows.Select(w => new FlexibleSegment
        {
            TimeIn = w.TimeIn, TimeOut = w.TimeOut, ClockInBufferHours = w.ClockInBufferHours, ClockOutBufferHours = w.ClockOutBufferHours,
        })],
        ClockInBufferBeforeHours = ClockInBufferBeforeHours,
        ClockInBufferAfterHours = ClockInBufferAfterHours,
        ClockOutBufferBeforeHours = ClockOutBufferBeforeHours,
        ClockOutBufferAfterHours = ClockOutBufferAfterHours,
        OvertimeEligibleOverride = OvertimeEligible,
        NightDiffEligibleOverride = NightDiffEligible,
        ApplyOvertimeRatePercentageOverride = ApplyOvertimeRatePercentage,
        OvertimeRatePercentageOverride = OvertimeRatePercentage,
        NightDiffRatePercentageOverride = NightDiffRatePercentage,
    };
}

/// <summary>One of a split shift's windows; its buffers are null for the policy's.</summary>
public sealed record DayWindow(TimeOnly TimeIn, TimeOnly TimeOut, decimal? ClockInBufferHours = null, decimal? ClockOutBufferHours = null);

/// <summary>One employee's scheduled day.</summary>
public sealed record ScheduleDay(int Pin, DateOnly Date, DayShape Shape);

/// <param name="Pins">Whose; null for everyone's.</param>
public sealed record ScheduleRequest(DateOnly From, DateOnly To, IReadOnlyList<int>? Pins = null);

/// <summary>The same day for each of these employees on each of these dates, in place of what they had.</summary>
public sealed record ScheduleApplyRequest(IReadOnlyList<int> Pins, IReadOnlyList<DateOnly> Dates, DayShape Shape);

public sealed record ScheduleClearRequest(IReadOnlyList<int> Pins, IReadOnlyList<DateOnly> Dates);

/// <summary>An employee of a schedule workbook, on the sheet <paramref name="Sheet"/>, which is their department's.</summary>
public sealed record ScheduleImportEmployee(string Sheet, int Pin, string LastName, string FirstName, IReadOnlyList<ImportedDay> Days);

public sealed record ImportedDay(DateOnly Date, DayShape Shape);

public sealed record ScheduleImportRequest(IReadOnlyList<ScheduleImportEmployee> Employees);

/// <summary>A holiday; a new one has Id 0.</summary>
public sealed record HolidayDetail(int Id, DateOnly Date, string Name, HolidayKind Kind);
