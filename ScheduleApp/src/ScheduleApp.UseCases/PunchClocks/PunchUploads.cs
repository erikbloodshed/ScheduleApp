using System.Globalization;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.UseCases.PunchClocks;

/// <summary>
/// The server's side of ZKTeco's push protocol: a clock says hello, sends its punches as they're made, and asks for
/// commands. It has no session, as a clock can't sign in, so it can only add punches: nothing here reads or changes any
/// other record.
/// </summary>
public sealed class PunchUploads(ConnectedClocks clocks, IPunchRepository punches, IChangeFeed changes)
{
    private const string Refused = "ERROR\r\n";
    private const string Accepted = "OK\r\n";

    /// <summary>What a clock is told when it connects: where to go on from, and to send each punch at once.</summary>
    public string Hello(string? serialNumber)
    {
        if (Heard(serialNumber) is not { } clock)
        {
            return Refused;
        }

        // The names are the push protocol's own, a line each. Local time is 8 hours ahead of UTC; Delay is in seconds, TransInterval in minutes.
        return string.Join("\r\n",
            $"GET OPTION FROM: {clock.SerialNumber}",
            string.Create(CultureInfo.InvariantCulture, $"ATTLOGStamp={clock.Received}"),
            string.Create(CultureInfo.InvariantCulture, $"OPERLOGStamp={clock.OtherReceived}"),
            "ErrorDelay=30",
            "Delay=10",
            "TransTimes=00:00;23:59",
            "TransInterval=1",
            "TransFlag=TransData AttLog\tOpLog\tAttPhoto\tEnrollUser\tChgUser\tEnrollFP\tChgFP\tUserPic",
            "TimeZone=8",
            "Realtime=1",
            "Encrypt=0",
            string.Empty);
    }

    /// <summary>
    /// Keeps the punches a clock sends. It's told how many were read only once they're saved: on any failure it sends them
    /// again.
    /// </summary>
    /// <param name="table">What the clock says it's sending: ATTLOG for punches. The rest is taken, and not kept.</param>
    public async Task<string> ReceiveAsync(string? serialNumber, string? table, string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Heard(serialNumber) is not { } clock)
        {
            return Refused;
        }

        if (!string.IsNullOrEmpty(table) && !table.Equals("ATTLOG", StringComparison.OrdinalIgnoreCase))
        {
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;
            clock.AddOtherReceived(lines);
            return $"OK: {lines}\r\n";
        }

        var read = PunchLines.ReadUpload(text, clock.SerialNumber);
        if (read.Punches.Count > 0)
        {
            var added = await punches.AddNewAsync(read.Punches, cancellationToken);
            clock.AddReceived(read.Punches.Count);
            clocks.Note(clock.SerialNumber, $"Sent {Count(read.Punches.Count, "punch", "punches")}, {added} new.");
            if (added > 0)
            {
                List<int> pins = [.. read.Punches.Select(p => p.EmployeeId).Distinct().Take(2)];
                changes.Published(ChangeArea.Punches, pins.Count == 1 ? pins[0] : 0);
            }
        }

        if (read.NotANumber > 0)
        {
            clocks.Note(clock.SerialNumber, $"{Count(read.NotANumber, "punch", "punches")} left out: the ID on the clock isn't a number.");
        }

        return $"OK: {read.Punches.Count}\r\n";
    }

    /// <summary>The next command waiting for the clock, or that there's none.</summary>
    public string NextCommand(string? serialNumber) =>
        Heard(serialNumber) is { } clock && clock.Waiting.TryDequeue(out var command) ? command + "\r\n" : Accepted;

    /// <summary>What a clock says came of a command.</summary>
    public string CommandDone(string? serialNumber, string text)
    {
        if (Heard(serialNumber) is { } clock)
        {
            clocks.Note(clock.SerialNumber, $"Answered a command: {(text.Length > 200 ? text[..200] : text).Trim()}");
        }

        return Accepted;
    }

    private ConnectedClocks.Clock? Heard(string? serialNumber) =>
        serialNumber?.Trim() is { Length: > 0 and <= Domain.Entities.AttendanceLog.DeviceSerialNumberMaxLength } serial && serial.All(char.IsAsciiLetterOrDigit)
            ? clocks.Heard(serial)
            : null;

    private static string Count(int number, string one, string many) => $"{number} {(number == 1 ? one : many)}";
}
