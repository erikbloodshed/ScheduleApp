using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The keys new records were saved with (docs/adr/0021).</summary>
public interface ISaveKeyRepository
{
    /// <summary>The save made with <paramref name="key"/>; null when there's none.</summary>
    Task<SaveKey?> FindAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>Keeps <paramref name="key"/>, dated now, in place of one the same, and lets go of those past their days.</summary>
    Task KeepAsync(SaveKey key, CancellationToken cancellationToken);
}
