using Microsoft.EntityFrameworkCore;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Import;

/// <summary>This ScheduleApp's database, which has to be up to date and without records: the rows keep the Ids they had.</summary>
internal sealed class NewDatabase(string connectionString)
{
    private readonly DbContextOptions<ScheduleAppDbContext> _options = ScheduleAppDbContext.CreateOptions(connectionString);

    private static readonly Type[] Kept =
    [
        typeof(Department), typeof(Employee), typeof(Holiday), typeof(ScheduleEntry), typeof(FlexibleSegment), typeof(AttendanceLog), typeof(ManualAttendanceLog),
        typeof(DayPunchPairing), typeof(DayPunchPairingSlot), typeof(PayrollRun), typeof(PayrollRunEmployee), typeof(PayrollAdjustment), typeof(PayrollUndertimeWaiver),
    ];

    /// <summary>Refuses a database that isn't made yet, or has records already.</summary>
    public async Task EnsureReadyAsync()
    {
        await using var context = new ScheduleAppDbContext(_options);
        if ((await context.Database.GetPendingMigrationsAsync()).Any())
        {
            throw new BusinessRuleException("The new database isn't made or isn't up to date: start ScheduleApp Server once, then run this again.");
        }

        if (await context.Employees.AnyAsync() || await context.Departments.AnyAsync() || await context.Holidays.AnyAsync() || await context.PayrollRuns.AnyAsync()
            || await context.PayrollAdjustments.AnyAsync() || await context.AttendanceLogs.AnyAsync() || await context.ManualAttendanceLogs.AnyAsync())
        {
            throw new BusinessRuleException("The new database has records already. This copies into an empty one alone, so nothing entered is mixed up or lost.");
        }
    }

    /// <summary>
    /// Writes it all in one transaction, reads it back, and keeps it only when <paramref name="isRight"/> says that's the same.
    /// </summary>
    /// <returns>Whether it was kept.</returns>
    public async Task<bool> WriteAsync(AppData data, IReadOnlyList<User> users, AppSettings settings, Func<AppData, bool> isRight)
    {
        await using var context = new ScheduleAppDbContext(_options);
        await using var transaction = await context.Database.BeginTransactionAsync();
        context.ChangeTracker.AutoDetectChangesEnabled = false;
        foreach (var (_, rows) in data.Tables)
        {
            context.AddRange(rows);
        }

        var known = await context.Users.Select(u => u.UserName).ToListAsync();
        context.AddRange(users.Where(u => !known.Contains(u.UserName, StringComparer.OrdinalIgnoreCase)));
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await context.AttendancePolicies.ExecuteDeleteAsync();
        await context.PayrollPolicies.ExecuteDeleteAsync();
        await context.PunchClockSettings.ExecuteDeleteAsync();
        context.AddRange(settings.Attendance, settings.Payroll, settings.PunchClock);
        await context.SaveChangesAsync();
        await ContinueIdsAsync(context);

        var isKept = isRight(await ReadAsync(context));
        if (isKept)
        {
            await transaction.CommitAsync();
        }

        return isKept;
    }

    private static async Task<AppData> ReadAsync(ScheduleAppDbContext context) => new()
    {
        Departments = await RowsAsync<Department>(context),
        Employees = await RowsAsync<Employee>(context),
        Holidays = await RowsAsync<Holiday>(context),
        ScheduleEntries = await RowsAsync<ScheduleEntry>(context),
        FlexibleSegments = await RowsAsync<FlexibleSegment>(context),
        Punches = await RowsAsync<AttendanceLog>(context),
        ManualEntries = await RowsAsync<ManualAttendanceLog>(context),
        Pairings = await RowsAsync<DayPunchPairing>(context),
        PairingSlots = await RowsAsync<DayPunchPairingSlot>(context),
        PayrollGroups = await RowsAsync<PayrollRun>(context),
        PayrollGroupEmployees = await RowsAsync<PayrollRunEmployee>(context),
        PayrollLines = await RowsAsync<PayrollAdjustment>(context),
        UndertimeWaivers = await RowsAsync<PayrollUndertimeWaiver>(context),
    };

    private static async Task<IReadOnlyList<T>> RowsAsync<T>(ScheduleAppDbContext context)
        where T : class => await context.Set<T>().AsNoTracking().IgnoreAutoIncludes().OrderBy(r => EF.Property<int>(r, "Id")).ToListAsync();

    // Rows given their own Id leave the table's counter where it was: the next one added would ask for an Id that's taken.
    private static async Task ContinueIdsAsync(ScheduleAppDbContext context)
    {
        foreach (var type in Kept.Select(t => context.Model.FindEntityType(t)!))
        {
            var table = $"\"{context.Model.GetDefaultSchema() ?? ScheduleAppDbContext.Section}\".\"{type.GetTableName()}\"";
#pragma warning disable EF1002 // The names are the model's.
            await context.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence('{table}', 'id'), GREATEST((SELECT COALESCE(MAX(id), 0) FROM {table}), 1), EXISTS (SELECT 1 FROM {table}))");
#pragma warning restore EF1002
        }
    }
}
