namespace ScheduleApp.Setup;

/// <summary>
/// What setup found on this PC before asking anything (docs/adr/0026): what every app's setup looks for
/// (<see cref="Tinapayan.Shared.Setup.Machine"/>), and which ScheduleApp Server's PC or workstation it is.
/// </summary>
public sealed record Machine : Tinapayan.Shared.Setup.Machine
{
    public Machine()
    {
    }

    /// <summary>The PC as every app's setup found it, to add ScheduleApp's own to.</summary>
    public Machine(Tinapayan.Shared.Setup.Machine found)
        : base(found)
    {
    }

    /// <summary>ScheduleApp Server's Windows service is on this PC.</summary>
    public bool HasServer
    {
        get => HasApi;
        init => HasApi = value;
    }

    /// <summary>ScheduleApp Server is set up in PostgreSQL here, by an earlier setup, so nothing is asked again.</summary>
    public bool ServerConfigured { get; init; }

    /// <summary>The port ScheduleApp Server here takes the punch clocks' uploads on (docs/adr/0018), 0 for none.</summary>
    public int ClockPort { get; init; }

    /// <summary>The server's address the app on this PC has (HKLM\Software\ScheduleApp).</summary>
    public string? ServerAddress { get; init; }

    /// <summary>The certificate fingerprint the app on this PC trusts, if one was given.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>This PC's name, which the other PCs reach ScheduleApp Server by.</summary>
    public string ComputerName { get; init; } = "";

    /// <summary>The role installed: the server's PC is the one with ScheduleApp Server's service.</summary>
    public PcRole InstalledRole => HasServer ? PcRole.Server : PcRole.Workstation;
}
