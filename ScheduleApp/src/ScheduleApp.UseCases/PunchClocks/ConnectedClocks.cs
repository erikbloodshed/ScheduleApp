using System.Collections.Concurrent;

namespace ScheduleApp.UseCases.PunchClocks;

/// <summary>
/// The clocks heard from since the server started, with the commands waiting for each. Not kept: a clock that finds the
/// server started again sends its punches again, and the ones here already are left as they are.
/// </summary>
public sealed class ConnectedClocks(TimeProvider clock)
{
    private const int ActivityKept = 200;

    // Whoever is on the network can name a clock; the shop has a few.
    private const int MostClocks = 100;

    private readonly ConcurrentDictionary<string, Clock> _clocks = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<ClockActivity> _activity = new();

    /// <summary>What to type into a clock as its server; null when no uploads are taken.</summary>
    public string? Address { get; set; }

    public PunchClockStatus Status => new(
        Address,
        [.. _clocks.Values.OrderBy(c => c.SerialNumber).Select(c => new ConnectedClock(c.SerialNumber, c.LastSeenAt, c.Received, c.Waiting.Count))],
        [.. _activity.Reverse()]);

    /// <summary>The clock of that serial number, marked as heard from now; null when it's one too many to be the shop's.</summary>
    internal Clock? Heard(string serialNumber)
    {
        if (!_clocks.TryGetValue(serialNumber, out var found))
        {
            if (_clocks.Count >= MostClocks)
            {
                return null;
            }

            found = _clocks.GetOrAdd(serialNumber, sn => new Clock(sn));
            Note(serialNumber, "Connected.");
        }

        found.LastSeenAt = Now;
        return found;
    }

    internal Clock? Find(string serialNumber) => _clocks.GetValueOrDefault(serialNumber);

    internal void Note(string serialNumber, string text)
    {
        _activity.Enqueue(new(Now, serialNumber, text));
        while (_activity.Count > ActivityKept)
        {
            _activity.TryDequeue(out _);
        }
    }

    private DateTime Now => clock.GetLocalNow().DateTime;

    internal sealed class Clock(string serialNumber)
    {
        private int _lastCommand;
        private long _received;
        private long _otherReceived;

        public string SerialNumber { get; } = serialNumber;

        public DateTime LastSeenAt { get; set; }

        /// <summary>How many punches it has sent, which is where the protocol has it go on from.</summary>
        public long Received => Interlocked.Read(ref _received);

        /// <summary>The same, for everything else it sends.</summary>
        public long OtherReceived => Interlocked.Read(ref _otherReceived);

        public ConcurrentQueue<string> Waiting { get; } = new();

        public void AddReceived(int punches) => Interlocked.Add(ref _received, punches);

        public void AddOtherReceived(int lines) => Interlocked.Add(ref _otherReceived, lines);

        public void StartOver()
        {
            Interlocked.Exchange(ref _received, 0);
            Interlocked.Exchange(ref _otherReceived, 0);
        }

        public void Ask(string command) => Waiting.Enqueue($"C:{Interlocked.Increment(ref _lastCommand)}:{command}");
    }
}
