using ScheduleApp.ApplicationCore.Attendance;

namespace ScheduleApp.Components.Pages.Attendance;

/// <summary>The colour of what a day came to: a class of screens.css.</summary>
public static class StatusCss
{
    public static string Of(PunchStatus status) => status switch
    {
        PunchStatus.Absent => "status-absent",
        PunchStatus.Partial => "status-partial",
        PunchStatus.Leave => "status-leave",
        PunchStatus.OfficialBusiness => "status-business",
        PunchStatus.RestDay => "status-rest",
        _ => "status-complete",
    };
}
