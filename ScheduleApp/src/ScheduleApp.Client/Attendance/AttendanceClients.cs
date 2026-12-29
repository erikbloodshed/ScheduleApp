using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Client.Connection;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Client.Attendance;

/// <summary>IAttendanceQueries over the wire: <c>/api/v1/attendance</c>.</summary>
public sealed class AttendanceQueriesClient(ServerConnection server) : IAttendanceQueries
{
    public Task<AttendanceRunResult> GetAsync(AttendanceRequest request, CancellationToken cancellationToken) =>
        server.PostAsync(
            "/api/v1/attendance/compute", request, AttendanceWireJson.Default.AttendanceRequest, AttendanceWireJson.Default.AttendanceRunResult, cancellationToken);

    public Task<IReadOnlyList<AttendanceLog>> ListPunchesAsync(AttendanceRequest request, CancellationToken cancellationToken) =>
        server.PostAsync(
            "/api/v1/attendance/punches", request, AttendanceWireJson.Default.AttendanceRequest, AttendanceWireJson.Default.IReadOnlyListAttendanceLog, cancellationToken);

    public Task<PunchDay> GetPunchDayAsync(int pin, DateOnly date, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/attendance/days/{pin}/{date:yyyy-MM-dd}"), AttendanceWireJson.Default.PunchDay, cancellationToken);
}

/// <summary>IPunchEditor over the wire: <c>/api/v1/attendance</c>.</summary>
public sealed class PunchEditorClient(ServerConnection server) : IPunchEditor
{
    public async Task<int> SaveManualAsync(ManualEntryRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/attendance/manual", request, AttendanceWireJson.Default.ManualEntryRequest, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteManualAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/attendance/manual/{id}"), cancellationToken);

    public Task<ImportCount> ImportManualAsync(ManualEntryImportRequest request, CancellationToken cancellationToken) =>
        server.PostAsync(
            "/api/v1/attendance/manual/import", request, AttendanceWireJson.Default.ManualEntryImportRequest, AttendanceWireJson.Default.ImportCount, cancellationToken);

    public Task<ImportCount> ImportFileAsync(PunchImportRequest request, CancellationToken cancellationToken) =>
        server.PostAsync(
            "/api/v1/attendance/punches/import", request, AttendanceWireJson.Default.PunchImportRequest, AttendanceWireJson.Default.ImportCount, cancellationToken);

    public Task SavePairingAsync(PairingSaveRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/attendance/pairings", request, AttendanceWireJson.Default.PairingSaveRequest, cancellationToken);

    public Task ResetPairingAsync(int pin, DateOnly date, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/attendance/pairings/{pin}/{date:yyyy-MM-dd}"), cancellationToken);
}

/// <summary>IPunchClocks over the wire: <c>/api/v1/punch-clocks</c>.</summary>
public sealed class PunchClocksClient(ServerConnection server) : IPunchClocks
{
    public Task<PunchClockStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/punch-clocks", SettingsWireJson.Default.PunchClockStatus, cancellationToken);

    public Task SendAsync(PunchClockCommand command, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/punch-clocks/commands", command, SettingsWireJson.Default.PunchClockCommand, cancellationToken);

    public Task<PunchClockFetch> FetchAsync(CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/punch-clocks/fetch", new TextResult(string.Empty), WireJson.Default.TextResult, SettingsWireJson.Default.PunchClockFetch, cancellationToken);
}
