using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Queries;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="IPunchRepository"/>
public sealed class PunchRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : IPunchRepository
{
    public Task<IReadOnlyList<AttendanceLog>> ListAsync(
        DateTime from, DateTime to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<AttendanceLog>(PunchesSql<AttendanceLog>("attendance_logs", pins), Parameters(from, to, pins), cancellationToken);

    // One statement, so a punch two clocks, or a clock and a file, bring at once is kept once and refuses neither.
    public async Task<int> AddNewAsync(IReadOnlyCollection<AttendanceLog> punches, CancellationToken cancellationToken)
    {
        if (punches.Count == 0)
        {
            return 0;
        }

        var pins = punches.Select(p => p.EmployeeId).ToArray();
        var times = new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Array | NpgsqlDbType.Timestamp, Value = punches.Select(p => p.Timestamp).ToArray() };
        var types = punches.Select(p => p.PunchType).ToArray();
        var sources = punches.Select(p => p.Source.ToString()).ToArray();
        var devices = punches.Select(p => p.DeviceSerialNumber).ToArray();
        return await dbContextFactory.WriteAsync(
            db => db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO attendance_logs (employee_id, timestamp, punch_type, source, device_serial_number, imported_at)
                SELECT employee_id, timestamp, punch_type, source, device_serial_number, {new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Timestamp, Value = db.LocalNow() }}
                FROM unnest({pins}, {times}, {types}, {sources}, {devices}) AS p (employee_id, timestamp, punch_type, source, device_serial_number)
                ORDER BY employee_id, timestamp, punch_type
                ON CONFLICT (employee_id, timestamp, punch_type) DO NOTHING
                """,
                cancellationToken),
            cancellationToken);
    }

    public Task<IReadOnlyList<ManualAttendanceLog>> ListManualAsync(
        DateTime from, DateTime to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<ManualAttendanceLog>(PunchesSql<ManualAttendanceLog>("manual_attendance_logs", pins), Parameters(from, to, pins), cancellationToken);

    public Task<ManualAttendanceLog?> FindManualAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync(db => db.ManualAttendanceLogs.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken), cancellationToken);

    public async Task<int> SaveManualAsync(ManualAttendanceLog entry, CancellationToken cancellationToken)
    {
        await dbContextFactory.WriteAsync(
            async db =>
            {
                if (entry.Id == 0)
                {
                    entry.CreatedAt = db.LocalNow();
                    db.ManualAttendanceLogs.Add(entry);
                    return 0;
                }

                return await db.ManualAttendanceLogs.Where(p => p.Id == entry.Id).ExecuteUpdateAsync(
                    set => set.SetProperty(p => p.EmployeeId, entry.EmployeeId).SetProperty(p => p.Timestamp, entry.Timestamp)
                        .SetProperty(p => p.PunchType, entry.PunchType).SetProperty(p => p.Reason, entry.Reason)
                        .SetProperty(p => p.EnteredBy, entry.EnteredBy),
                    cancellationToken);
            },
            cancellationToken);
        return entry.Id;
    }

    public Task<int> AddNewManualAsync(IReadOnlyCollection<ManualAttendanceLog> entries, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                if (entries.Count == 0)
                {
                    return 0;
                }

                var now = db.LocalNow();
                var (from, to) = (entries.Min(p => p.Timestamp), entries.Max(p => p.Timestamp));
                var kept = (await db.ManualAttendanceLogs.Where(p => p.Timestamp >= from && p.Timestamp <= to)
                    .Select(p => new { p.EmployeeId, p.Timestamp, p.PunchType }).ToListAsync(cancellationToken)).ToHashSet();
                var added = entries.Where(p => kept.Add(new { p.EmployeeId, p.Timestamp, p.PunchType })).ToList();
                foreach (var entry in added)
                {
                    entry.Id = 0;
                    entry.CreatedAt = now;
                }

                db.ManualAttendanceLogs.AddRange(added);
                return added.Count;
            },
            cancellationToken);

    public Task DeleteManualAsync(int id, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(db => db.ManualAttendanceLogs.Where(p => p.Id == id).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    public Task<IReadOnlyList<DayPunchPairing>> ListPairingsAsync(
        DateOnly from, DateOnly to, IReadOnlyCollection<int>? pins, CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<DayPunchPairing>>(
            async db =>
            {
                var pairings = db.DayPunchPairings.AsNoTracking().Where(p => p.Date >= from && p.Date <= to);
                if (pins is not null)
                {
                    pairings = pairings.Where(p => pins.Contains(p.EmployeeId));
                }

                return await pairings.Include(p => p.Slots.OrderBy(s => s.Id)).OrderBy(p => p.Id).ToListAsync(cancellationToken);
            },
            cancellationToken);

    public Task SavePairingAsync(DayPunchPairing pairing, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            async db =>
            {
                await db.DayPunchPairings.Where(p => p.EmployeeId == pairing.EmployeeId && p.Date == pairing.Date).ExecuteDeleteAsync(cancellationToken);
                pairing.Id = 0;
                pairing.EditedAt = db.LocalNow();
                foreach (var slot in pairing.Slots)
                {
                    slot.Id = 0;
                    slot.DayPunchPairingId = 0;
                }

                db.DayPunchPairings.Add(pairing);
                return 0;
            },
            cancellationToken);

    public Task DeletePairingAsync(int pin, DateOnly date, CancellationToken cancellationToken) =>
        dbContextFactory.WriteAsync(
            db => db.DayPunchPairings.Where(p => p.EmployeeId == pin && p.Date == date).ExecuteDeleteAsync(cancellationToken), cancellationToken);

    private static string PunchesSql<T>(string table, IReadOnlyCollection<int>? pins) =>
        $"""
        SELECT {Columns.Of<T>("p")} FROM {table} p
        WHERE p.timestamp >= @from AND p.timestamp <= @to{(pins is null ? "" : $" AND p.employee_id IN ({DapperReads.IdsTable})")}
        ORDER BY p.timestamp, p.id
        """;

    private static object Parameters(DateTime from, DateTime to, IReadOnlyCollection<int>? pins) =>
        new { from, to, ids = DapperReads.IdList(pins ?? []) };
}
