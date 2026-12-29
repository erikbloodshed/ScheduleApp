using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>Reads a punch clock over the network, at the address in Settings.</summary>
public interface IPunchClockReader
{
    /// <summary>Every punch the clock has; refused, in words for the user, when it can't be reached.</summary>
    Task<PunchClockContents> ReadAsync(PunchClockSettings settings, CancellationToken cancellationToken);
}

/// <summary>What a clock says it is, and every punch it has.</summary>
public sealed record PunchClockContents(string Name, string SerialNumber, ReadPunches Read);
