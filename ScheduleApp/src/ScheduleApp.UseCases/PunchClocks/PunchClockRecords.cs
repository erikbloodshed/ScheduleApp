namespace ScheduleApp.UseCases.PunchClocks;

/// <summary>The clocks that send their punches here.</summary>
/// <param name="Address">What to type into a clock as its server; null when this server takes no uploads.</param>
/// <param name="Clocks">Those heard from since the server started.</param>
/// <param name="Activity">What they sent lately, newest first.</param>
public sealed record PunchClockStatus(string? Address, IReadOnlyList<ConnectedClock> Clocks, IReadOnlyList<ClockActivity> Activity);

/// <param name="WaitingCommands">Commands it hasn't asked for yet.</param>
public sealed record ConnectedClock(string SerialNumber, DateTime LastSeenAt, long PunchesReceived, int WaitingCommands);

public sealed record ClockActivity(DateTime At, string SerialNumber, string Text);

/// <summary>What to have a clock do, the next time it asks.</summary>
/// <param name="From">With <see cref="ClockAction.SendPunches"/>: the first day; null for all of them.</param>
public sealed record PunchClockCommand(string SerialNumber, ClockAction Action, DateOnly? From = null, DateOnly? To = null);

public enum ClockAction
{
    /// <summary>Send its punches of some days again.</summary>
    SendPunches,

    /// <summary>Forget what it has sent, and send everything as if it were new here.</summary>
    StartOver,

    /// <summary>Look for something to send.</summary>
    Check,

    Restart,
}

/// <summary>What came of reading the clock in Settings.</summary>
/// <param name="NotANumber">Punches left out, their ID on the clock being no number.</param>
public sealed record PunchClockFetch(string Name, string SerialNumber, int Total, int Added, int NotANumber);
