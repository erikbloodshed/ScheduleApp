using ScheduleApp.Client.Connection;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Settings;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Client.Settings;

/// <summary>ISettingsEditor over the wire: <c>/api/v1/settings</c>.</summary>
public sealed class SettingsEditorClient(ServerConnection server) : ISettingsEditor
{
    public Task<AttendancePolicy> GetAttendanceAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/attendance", SettingsWireJson.Default.AttendancePolicy, cancellationToken);

    public Task SaveAttendanceAsync(AttendancePolicy policy, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/attendance", policy, SettingsWireJson.Default.AttendancePolicy, cancellationToken);

    public Task<PayrollPolicy> GetPayrollAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/payroll", SettingsWireJson.Default.PayrollPolicy, cancellationToken);

    public Task SavePayrollAsync(PayrollPolicy policy, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/payroll", policy, SettingsWireJson.Default.PayrollPolicy, cancellationToken);

    public Task<PunchClockSettings> GetPunchClockAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/settings/punch-clock", SettingsWireJson.Default.PunchClockSettings, cancellationToken);

    public Task SavePunchClockAsync(PunchClockSettings settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/settings/punch-clock", settings, SettingsWireJson.Default.PunchClockSettings, cancellationToken);
}
