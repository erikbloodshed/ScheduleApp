namespace ScheduleApp.Domain.Enums;

/// <summary>How a punch got here. Kept by name.</summary>
public enum AttendanceLogSource
{
    /// <summary>A punch clock's exported .dat file.</summary>
    File = 0,

    /// <summary>Sent by the clock itself.</summary>
    Adms = 1,

    /// <summary>Fetched from the clock.</summary>
    Network = 2,

    /// <summary>A manual entry among the punches; never kept as one.</summary>
    Manual = 3,
}

/// <summary>Which end of a stretch of work a punch is. Kept by name.</summary>
public enum PairingRole
{
    In,
    Out,
}

/// <summary>How a punch clock is spoken to. Kept by name.</summary>
public enum PunchClockTransport
{
    Tcp,
    Udp,
}
