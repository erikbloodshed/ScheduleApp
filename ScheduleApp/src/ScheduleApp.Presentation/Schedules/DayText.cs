using System.Globalization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>A scheduled day in a few words, as the calendar has it: "5:00 AM-3:00 PM", "Flexible (8h, 5:00 AM-9:00 PM)".</summary>
public static class DayText
{
    public static string Of(DayShape shape)
    {
        var details = DetailsOf(shape);
        return shape.ScheduleType switch
        {
            ScheduleType.Leave => shape.IsPaidLeave == false ? "Unpaid Leave" : "Leave",
            ScheduleType.Normal => details ?? shape.ScheduleType.ToText(),
            ScheduleType.Flexible or ScheduleType.SplitShift => details is null ? shape.ScheduleType.ToText() : $"{shape.ScheduleType.ToText()} ({details})",
            _ => details is null ? shape.ScheduleType.ToText() : $"{shape.ScheduleType.ToText()} {details}",
        };
    }

    /// <summary>What's left to say of a day beside its type's name, for a cell that has the name already; null when nothing is.</summary>
    public static string? DetailsOf(DayShape shape)
    {
        var entry = shape.ToEntry();
        var hours = shape.WorkTimeHours is { } h ? $"{h.ToString("0.##", CultureInfo.CurrentCulture)}h" : null;
        return shape.ScheduleType switch
        {
            ScheduleType.Leave => shape.IsPaidLeave == false ? "Unpaid" : "Paid",
            ScheduleType.SplitShift => Joined(hours, string.Join(" + ", entry.FlexibleSegments.Select(WindowOf))),
            ScheduleType.Flexible => Joined(hours, WindowOf(shape)),
            _ => entry is { TimeIn: { } timeIn, TimeOut: { } timeOut } ? Range(timeIn, timeOut, entry.CrossesMidnight) : null,
        };
    }

    /// <summary>A text two days share when nothing about them differs: a shape's windows are a list, which no two records share.</summary>
    public static string KeyOf(DayShape shape) => $"{shape with { Windows = [] }}|{string.Join('|', shape.Windows)}";

    private static string? Joined(params IEnumerable<string?> parts) =>
        string.Join(", ", parts.Where(p => !string.IsNullOrEmpty(p))) is { Length: > 0 } text ? text : null;

    private static string WindowOf(FlexibleSegment window) => Range(window.TimeIn, window.TimeOut, window.CrossesMidnight);

    private static string? WindowOf(DayShape shape) => (shape.RestrictedTimeIn, shape.RestrictedTimeOut) switch
    {
        ({ } from, { } to) => Range(from, to, to <= from),
        ({ } from, null) => $"from {Time(from)}",
        (null, { } to) => $"until {Time(to)}",
        _ => null,
    };

    private static string Range(TimeOnly from, TimeOnly to, bool isOvernight) => $"{Time(from)}-{Time(to)}{(isOvernight ? " (+1)" : null)}";

    private static string Time(TimeOnly time) => time.ToString("h:mm tt", CultureInfo.CurrentCulture);
}
