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
