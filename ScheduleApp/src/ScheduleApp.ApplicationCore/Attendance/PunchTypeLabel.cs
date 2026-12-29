using System.Globalization;

namespace ScheduleApp.ApplicationCore.Attendance;

/// <summary>
/// What a punch clock's punch type is called. The breaks and overtime are what clocks with those keys send; a manual entry is
/// a clock-in or a clock-out. No rule goes by the type.
/// </summary>
public static class PunchTypeLabel
{
    public const int ClockIn = 0;
    public const int ClockOut = 1;

    public static string ToText(int punchType) => punchType switch
    {
        ClockIn => "Clock In",
        ClockOut => "Clock Out",
        2 => "Break Out",
        3 => "Break In",
        4 => "Overtime In",
        5 => "Overtime Out",
        _ => string.Create(CultureInfo.InvariantCulture, $"Unknown ({punchType})"),
    };
}
