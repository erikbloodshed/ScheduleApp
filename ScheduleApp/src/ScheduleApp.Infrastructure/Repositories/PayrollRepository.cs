using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IPayrollRepository"/>
public sealed class PayrollRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IPayrollRepository
{
    public Task<IReadOnlyList<PayrollAdjustment>> ListAdjustmentsAsync(
        IReadOnlyCollection<int> pins, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<PayrollAdjustment>>(
            async db => await db.PayrollAdjustments.AsNoTracking()
                .Where(a => pins.Contains(a.EmployeeId) && a.PeriodStart == periodStart && a.PeriodEnd == periodEnd)
                .OrderBy(a => a.EmployeeId).ThenBy(a => a.CreatedAt).ThenBy(a => a.Id).ToListAsync(cancellationToken),
            cancellationToken);

    public Task<PayrollAdjustment?> FindAdjustmentAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => db.PayrollAdjustments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, cancellationToken), cancellationToken);

    public Task<PayrollAdjustment?> FindAdjustmentAsync(
        int pin, DateOnly periodStart, DateOnly periodEnd, PayrollAdjustmentType type, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(
            db => db.PayrollAdjustments.AsNoTracking()
                .Where(a => a.EmployeeId == pin && a.PeriodStart == periodStart && a.PeriodEnd == periodEnd && a.Type == type)
                .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id).FirstOrDefaultAsync(cancellationToken),
            cancellationToken);

    public async Task<int> SaveAdjustmentAsync(PayrollAdjustment adjustment, CancellationToken cancellationToken)
    {
        if (adjustment.Id == 0)
        {
            await AddAdjustmentsAsync([adjustment], cancellationToken);
            return adjustment.Id;
        }

        await dbContextFactory.WriteAsync(
            db => db.PayrollAdjustments.Where(a => a.Id == adjustment.Id).ExecuteUpdateAsync(
                set => set.SetProperty(a => a.Type, adjustment.Type).SetProperty(a => a.Amount, adjustment.Amount)
                    .SetProperty(a => a.Description, adjustment.Description).SetProperty(a => a.EnteredBy, adjustment.EnteredBy),
                cancellationToken),
            cancellationToken);
        return adjustment.Id;
    }

    public Task AddAdjustmentsAsync(IReadOnlyCollection<PayrollAdjustment> adjustments, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            db =>
            {
                var now = db.LocalNow();
                foreach (var adjustment in adjustments)
                {
                    adjustment.CreatedAt = now;
                }

                db.PayrollAdjustments.AddRange(adjustments);
                return Task.FromResult(0);
            },
            cancellationToken);

    public Task DeleteAdjustmentAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.PayrollAdjustments.Where(a => a.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    public Task<IReadOnlySet<int>> ListWaivedAsync(
        IReadOnlyCollection<int> pins, DateOnly periodStart, DateOnly periodEnd, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlySet<int>>(
            async db => (await db.PayrollUndertimeWaivers
                .Where(w => pins.Contains(w.EmployeeId) && w.PeriodStart == periodStart && w.PeriodEnd == periodEnd)
                .Select(w => w.EmployeeId).ToListAsync(cancellationToken)).ToHashSet(),
            cancellationToken);

    public Task SetWaivedAsync(int pin, DateOnly periodStart, DateOnly periodEnd, bool waived, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                var there = db.PayrollUndertimeWaivers.Where(w => w.EmployeeId == pin && w.PeriodStart == periodStart && w.PeriodEnd == periodEnd);
                if (!waived)
                {
                    await there.ExecuteDeleteAsync(cancellationToken);
                }
                else if (!await there.AnyAsync(cancellationToken))
                {
                    db.PayrollUndertimeWaivers.Add(new() { EmployeeId = pin, PeriodStart = periodStart, PeriodEnd = periodEnd, CreatedAt = db.LocalNow() });
                }

                return 0;
            },
            cancellationToken);

    public Task<IReadOnlyList<PayrollRun>> ListRunsAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<PayrollRun>>(
            async db => await Runs(db).OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).ToListAsync(cancellationToken), cancellationToken);

    public Task<PayrollRun?> FindRunAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => Runs(db).SingleOrDefaultAsync(r => r.Id == id, cancellationToken), cancellationToken);

    public async Task<int> AddRunAsync(PayrollRun run, CancellationToken cancellationToken)
    {
        await dbContextFactory.WriteAsync(
            db =>
            {
                run.CreatedAt = db.LocalNow();
                db.PayrollRuns.Add(run);
                return Task.FromResult(0);
            },
            cancellationToken);
        return run.Id;
    }

    public Task<int> AddToRunAsync(int runId, IReadOnlyCollection<int> pins, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                var there = await db.PayrollRunEmployees.Where(e => e.PayrollRunId == runId).Select(e => e.EmployeeId).ToListAsync(cancellationToken);
                var added = pins.Except(there).Select(pin => new PayrollRunEmployee { PayrollRunId = runId, EmployeeId = pin }).ToList();
                db.PayrollRunEmployees.AddRange(added);
                return added.Count;
            },
            cancellationToken);

    public Task RemoveFromRunAsync(int runId, int pin, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            db => db.PayrollRunEmployees.Where(e => e.PayrollRunId == runId && e.EmployeeId == pin).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    public Task DeleteRunAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.PayrollRuns.Where(r => r.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    private static IQueryable<PayrollRun> Runs(ScheduleAppDbContext db) => db.PayrollRuns.AsNoTracking().Include(r => r.Employees.OrderBy(e => e.Id));
}
