using System.Globalization;

namespace ScheduleApp.Presentation.Shared;

/// <summary>A day with its time as the forms say it: "Dec 9, 2026 10:11 AM".</summary>
internal static class TimeText
{
    public static string? Of(DateTime? at) => at?.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture);
}
