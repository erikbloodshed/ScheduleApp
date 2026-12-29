using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The punches the clocks recorded, the manual entries beside them, and the pairings set by hand.</summary>
public interface IPunchRepository
{
    /// <summary>The clocks' punches from one time to another, both included, by time.</summary>
    /// <param name="pins">Whose; null for everyone's, and those under an ID that's nobody's.</param>
    Task<IReadOnlyList<AttendanceLog>> ListAsync(DateTime from, DateTime to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken);

    /// <summary>Keeps the punches that aren't here yet, by employee, time and type; how many that was.</summary>
    Task<int> AddNewAsync(IReadOnlyCollection<AttendanceLog> punches, CancellationToken cancellationToken);

    /// <summary>The manual entries, likewise.</summary>
    Task<IReadOnlyList<ManualAttendanceLog>> ListManualAsync(DateTime from, DateTime to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken);

    Task<ManualAttendanceLog?> FindManualAsync(int id, CancellationToken cancellationToken);

    /// <summary>Adds the entry, or writes over the saved one with its Id, whose first time kept stays; the Id.</summary>
    Task<int> SaveManualAsync(ManualAttendanceLog entry, CancellationToken cancellationToken);

    /// <summary>Keeps the entries that aren't here yet, by employee, time and type; how many that was.</summary>
    Task<int> AddNewManualAsync(IReadOnlyCollection<ManualAttendanceLog> entries, CancellationToken cancellationToken);

    Task DeleteManualAsync(int id, CancellationToken cancellationToken);

    /// <summary>The pairings of the days from one date to another, each with its punches' places.</summary>
    Task<IReadOnlyList<DayPunchPairing>> ListPairingsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken);

    /// <summary>Keeps the pairing in place of the one its employee had that date.</summary>
    Task SavePairingAsync(DayPunchPairing pairing, CancellationToken cancellationToken);

    /// <summary>Lets go of a day's pairing, so its punches are paired by time again.</summary>
    Task DeletePairingAsync(int pin, DateOnly date, CancellationToken cancellationToken);
}
