using System.Globalization;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Domain.Time;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// Which fields a scheduled day of each type has, and what's right for them. A field its type doesn't have is dropped, never
/// kept to surprise whoever changes the type later.
/// </summary>
public static class ScheduleRules
{
    /// <summary>What a scheduled day has beside its employee and date.</summary>
    /// <returns>A new entry, for <see cref="For"/> to give each employee and date.</returns>
    public static ScheduleEntry Shape(ScheduleEntry day)
    {
        ArgumentNullException.ThrowIfNull(day);
        if (day.ScheduleType == ScheduleType.Leave)
        {
            return new() { ScheduleType = ScheduleType.Leave, IsPaidLeave = day.IsPaidLeave ?? true };
        }

        var shape = new ScheduleEntry { ScheduleType = day.ScheduleType };
        if (day.ScheduleType != ScheduleType.OfficialBusiness)
        {
            shape.OvertimeEligibleOverride = day.OvertimeEligibleOverride;
            shape.NightDiffEligibleOverride = day.NightDiffEligibleOverride;
            shape.ApplyOvertimeRatePercentageOverride = day.ApplyOvertimeRatePercentageOverride;
            shape.OvertimeRatePercentageOverride = NumberRules.NotNegative(day.OvertimeRatePercentageOverride, "the overtime rate");
            shape.NightDiffRatePercentageOverride = NumberRules.NotNegative(day.NightDiffRatePercentageOverride, "the night differential rate");
        }

        // A rest day has hours only when it's to be worked.
        if (day.ScheduleType == ScheduleType.RestDay && day.WorkTimeHours is null && day.TimeIn is null)
        {
            return shape;
        }

        shape.WorkTimeHours = NumberRules.Positive(day.WorkTimeHours ?? 0, "the work time in hours", NumberRules.HoursInADay);
        switch (day.ScheduleType)
        {
            case ScheduleType.Flexible:
                (shape.RestrictedTimeIn, shape.RestrictedTimeOut) = RestrictedWindowOf(day);
                break;
            case ScheduleType.SplitShift:
                shape.FlexibleSegments = WindowsOf(day.FlexibleSegments, shape.WorkTimeHours.Value);
                break;
            default:
                shape.TimeIn = day.TimeIn ?? throw new BusinessRuleException("Give the shift a time in.");
                break;
        }

        if (day.ScheduleType is ScheduleType.Normal or ScheduleType.RestDay)
        {
            shape.ClockInBufferBeforeHours = Buffer(day.ClockInBufferBeforeHours, "before the time in");
            shape.ClockInBufferAfterHours = Buffer(day.ClockInBufferAfterHours, "after the time in");
            shape.ClockOutBufferBeforeHours = Buffer(day.ClockOutBufferBeforeHours, "before the time out");
            shape.ClockOutBufferAfterHours = Buffer(day.ClockOutBufferAfterHours, "after the time out");
        }

        return shape;
    }

    /// <summary>One employee's day of a <see cref="Shape"/>.</summary>
    public static ScheduleEntry For(ScheduleEntry shape, int pin, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return new()
        {
            EmployeeId = pin,
            Date = date,
            ScheduleType = shape.ScheduleType,
            WorkTimeHours = shape.WorkTimeHours,
            TimeIn = shape.TimeIn,
            IsPaidLeave = shape.IsPaidLeave,
            RestrictedTimeIn = shape.RestrictedTimeIn,
            RestrictedTimeOut = shape.RestrictedTimeOut,
            ClockInBufferBeforeHours = shape.ClockInBufferBeforeHours,
            ClockInBufferAfterHours = shape.ClockInBufferAfterHours,
            ClockOutBufferBeforeHours = shape.ClockOutBufferBeforeHours,
            ClockOutBufferAfterHours = shape.ClockOutBufferAfterHours,
            OvertimeEligibleOverride = shape.OvertimeEligibleOverride,
            NightDiffEligibleOverride = shape.NightDiffEligibleOverride,
            ApplyOvertimeRatePercentageOverride = shape.ApplyOvertimeRatePercentageOverride,
            OvertimeRatePercentageOverride = shape.OvertimeRatePercentageOverride,
            NightDiffRatePercentageOverride = shape.NightDiffRatePercentageOverride,
            FlexibleSegments = [.. shape.FlexibleSegments.Select(s => new FlexibleSegment
            {
                TimeIn = s.TimeIn, TimeOut = s.TimeOut, ClockInBufferHours = s.ClockInBufferHours, ClockOutBufferHours = s.ClockOutBufferHours,
            })],
        };
    }

    /// <summary>
    /// Refuses hours on a rest day for someone who isn't paid for working one: their punches that day would be matched and
    /// then pay nothing.
    /// </summary>
    public static void EnsureMayWorkRestDay(ScheduleEntry shape, IEnumerable<Employee> employees)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is { ScheduleType: ScheduleType.RestDay, WorkTimeHours: not null }
            && employees.FirstOrDefault(e => !e.QualifiesForRestDayPay) is { } employee)
        {
            throw new BusinessRuleException($"{employee.DisplayName} isn't paid for rest days worked (Employees → Rest Day Pay), so a rest day of theirs has no hours.");
        }
    }

    // Both or neither: a day kept from before the window was asked for has none, and its punches count all day.
    private static (TimeOnly? In, TimeOnly? Out) RestrictedWindowOf(ScheduleEntry day) =>
        (day.RestrictedTimeIn, day.RestrictedTimeOut) switch
        {
            (null, null) => (null, null),
            (null, _) => throw new BusinessRuleException("Give the punching window a time in."),
            (_, null) => throw new BusinessRuleException("Give the punching window a time out."),
            var (timeIn, timeOut) when timeIn == timeOut => throw new BusinessRuleException("The punching window's time in and time out can't be the same."),
            var window => window,
        };

    private static List<FlexibleSegment> WindowsOf(IEnumerable<FlexibleSegment> given, decimal hours)
    {
        List<FlexibleSegment> windows = [.. given.OrderBy(s => s.TimeIn).Select(s => new FlexibleSegment
        {
            TimeIn = s.TimeIn,
            TimeOut = s.TimeOut,
            ClockInBufferHours = Buffer(s.ClockInBufferHours, "about a window's start"),
            ClockOutBufferHours = Buffer(s.ClockOutBufferHours, "about a window's end"),
        })];
        if (windows.Any(w => w.TimeIn == w.TimeOut))
        {
            throw new BusinessRuleException("A punching window's start and end can't be the same: remove the window, or give it other times.");
        }

        if (windows.Zip(windows.Skip(1)).Any(pair => pair.Second.TimeIn.ToTimeSpan() < EndOf(pair.First)))
        {
            throw new BusinessRuleException("Punching windows can't overlap: each starts when the one before it has ended, or later.");
        }

        var inAll = windows.Sum(w => Hours.Of(EndOf(w) - w.TimeIn.ToTimeSpan()));
        return windows.Count == 0 || hours <= inAll
            ? windows
            : throw new BusinessRuleException(
                $"The punching windows are {Text(inAll)} hours in all, less than the {Text(hours)} required: widen the windows, or require fewer hours.");
    }

    private static TimeSpan EndOf(FlexibleSegment window) =>
        window.TimeOut.ToTimeSpan() + (window.CrossesMidnight ? TimeSpan.FromDays(1) : TimeSpan.Zero);

    private static decimal? Buffer(decimal? hours, string where) =>
        NumberRules.NotNegative(hours, $"the hours to look for a punch {where}", NumberRules.HoursInADay);

    private static string Text(decimal hours) => hours.ToString("0.##", CultureInfo.InvariantCulture);
}
