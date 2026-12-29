using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The settings every PC shares: each one row, its defaults when there's none.</summary>
public interface ISettingsRepository
{
    Task<AttendancePolicy> GetAttendancePolicyAsync(CancellationToken cancellationToken);

    Task SaveAsync(AttendancePolicy policy, CancellationToken cancellationToken);

    Task<PayrollPolicy> GetPayrollPolicyAsync(CancellationToken cancellationToken);

    Task SaveAsync(PayrollPolicy policy, CancellationToken cancellationToken);

    Task<PunchClockSettings> GetPunchClockAsync(CancellationToken cancellationToken);

    Task SaveAsync(PunchClockSettings settings, CancellationToken cancellationToken);
}
