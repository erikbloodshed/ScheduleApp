using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="ISettingsRepository"/>
public sealed class SettingsRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : ISettingsRepository
{
    public Task<AttendancePolicy> GetAttendancePolicyAsync(CancellationToken cancellationToken) => GetAsync<AttendancePolicy>(cancellationToken);

    public Task<PayrollPolicy> GetPayrollPolicyAsync(CancellationToken cancellationToken) => GetAsync<PayrollPolicy>(cancellationToken);

    public Task<PunchClockSettings> GetPunchClockAsync(CancellationToken cancellationToken) => GetAsync<PunchClockSettings>(cancellationToken);

    public Task SaveAsync(AttendancePolicy policy, CancellationToken cancellationToken) =>
        SaveAsync(policy, (row, now) => (row.Id, row.UpdatedAt) = (AttendancePolicy.SingletonId, now), cancellationToken);

    public Task SaveAsync(PayrollPolicy policy, CancellationToken cancellationToken) =>
        SaveAsync(policy, (row, now) => (row.Id, row.UpdatedAt) = (PayrollPolicy.SingletonId, now), cancellationToken);

    public Task SaveAsync(PunchClockSettings settings, CancellationToken cancellationToken) =>
        SaveAsync(settings, (row, now) => (row.Id, row.UpdatedAt) = (PunchClockSettings.SingletonId, now), cancellationToken);

    private Task<T> GetAsync<T>(CancellationToken cancellationToken) where T : class, new() =>
        dbContextFactory.ReadAsync(async db => await db.Set<T>().AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new T(), cancellationToken);

    private Task<int> SaveAsync<T>(T row, Action<T, DateTime> stamp, CancellationToken cancellationToken) where T : class =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                stamp(row, db.LocalNow());
                db.Entry(row).State = await db.Set<T>().AnyAsync(cancellationToken) ? EntityState.Modified : EntityState.Added;
                return 0;
            },
            cancellationToken);
}
