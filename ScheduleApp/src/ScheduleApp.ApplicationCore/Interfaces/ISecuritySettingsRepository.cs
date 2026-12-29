using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>Settings → Sign-Ins's session hours and auto-lock: one row, its defaults when there's none.</summary>
public interface ISecuritySettingsRepository
{
    Task<SecuritySettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(SecuritySettings settings, CancellationToken cancellationToken);
}
