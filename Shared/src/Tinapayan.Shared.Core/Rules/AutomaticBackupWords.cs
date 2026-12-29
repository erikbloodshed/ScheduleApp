using System.Globalization;

namespace Tinapayan.Shared.Core.Rules;

/// <summary>
/// How an app words its automatic backups' messages (AutomaticBackups): where in it the backups are, and its dates, as
/// "October 29, 2026" unless it has a way of its own.
/// </summary>
/// <param name="Place">Where the backups are listed, to start a sentence: "The Backups tab in Settings".</param>
public sealed record AutomaticBackupWords(string Place)
{
    /// <summary>When a backup was tried or taken, shortly: "Oct 29, 9:00 AM".</summary>
    public Func<DateTime, string> Moment { get; init; } = time => time.ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture);

    /// <summary>A day in full: "October 29, 2026".</summary>
    public Func<DateTime, string> Day { get; init; } = time => time.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);

    /// <summary>A day of these weeks: "October 29".</summary>
    public Func<DateTime, string> ShortDay { get; init; } = time => time.ToString("MMMM d", CultureInfo.CurrentCulture);

    /// <summary>A day of these weeks and the time: "October 29 at 9:00 AM".</summary>
    public Func<DateTime, string> DayAndTime { get; init; } = time => time.ToString("MMMM d 'at' h:mm tt", CultureInfo.CurrentCulture);
}
