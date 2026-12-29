using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>What each day type is called on the screens and reports; a workbook that's read back has the type's own name.</summary>
public static class ScheduleTypeLabel
{
    public static string ToText(this ScheduleType type) => type switch
    {
        ScheduleType.OfficialBusiness => "Official Business",
        ScheduleType.SplitShift => "Split Shift",
        ScheduleType.RestDay => "Rest Day",
        _ => type.ToString(),
    };
}

/// <summary>What each kind of holiday is called on the screens, and what it pays in a line.</summary>
public static class HolidayKindLabel
{
    public static string ToText(this HolidayKind kind) => kind == HolidayKind.Special ? "Special Day" : "Regular Holiday";

    public static string ToNote(this HolidayKind kind) => kind == HolidayKind.Special
        ? "Who works it is paid its premium. No work, no pay for staff paid by the day."
        : "Who works it is paid its premium, and who doesn't is paid the day.";
}

/// <summary>What each outcome of a day is called on the screens and reports.</summary>
public static class PunchStatusLabel
{
    public static string ToText(this PunchStatus status) => status switch
    {
        PunchStatus.OfficialBusiness => "Official Business",
        PunchStatus.RestDay => "Rest Day",
        _ => status.ToString(),
    };
}
