using ScheduleApp.Domain.Enums;

namespace ScheduleApp.Domain.Entities;

/// <summary>
/// Where the punch clock is for the server to fetch its punches from (Settings → Punch Clock): one row at most
/// (<see cref="SingletonId"/>); no row reads as these defaults. A clock that sends its own punches needs none of it.
/// </summary>
public sealed class PunchClockSettings
{
    public const int SingletonId = 1;
    public const int AddressMaxLength = 100;
    public const int DefaultPort = 4370;

    public int Id { get; set; } = SingletonId;

    /// <summary>Its IP address or name on the shop's network; empty for none to fetch from.</summary>
    public string Address { get; set; } = string.Empty;

    public int Port { get; set; } = DefaultPort;

    /// <summary>The clock's own Comm Key; 0 for one that has none.</summary>
    public int CommKey { get; set; }

    public PunchClockTransport Transport { get; set; } = PunchClockTransport.Tcp;

    /// <summary>When it was last saved, local time (SavedVersionRules).</summary>
    public DateTime? UpdatedAt { get; set; }
}
