using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Components.Pages.Schedule;

/// <summary>The colour a type of day has everywhere it's shown: a class of screens.css, after "day-".</summary>
public static class ScheduleColour
{
    public static string Of(ScheduleType type) => type switch
    {
        ScheduleType.Leave => "leave",
        ScheduleType.Flexible => "flexible",
        ScheduleType.SplitShift => "split",
        ScheduleType.OfficialBusiness => "business",
        ScheduleType.RestDay => "rest",
        _ => "normal",
    };
}
