using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Settings;

namespace ScheduleApp.Server.Endpoints;

/// <summary>The settings every PC shares.</summary>
internal static class SettingsEndpoints
{
    public static IEndpointRouteBuilder MapSettings(this IEndpointRouteBuilder endpoints)
    {
        var settings = endpoints.MapGroup("/api/v1/settings").RequireAuthorization();
        settings.MapGet("/attendance", (ISettingsEditor editor, CancellationToken ct) => editor.GetAttendanceAsync(ct));
        settings.MapPut("/attendance", async (AttendancePolicy policy, ISettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SaveAttendanceAsync(policy, ct);
            return Results.NoContent();
        });
        settings.MapGet("/payroll", (ISettingsEditor editor, CancellationToken ct) => editor.GetPayrollAsync(ct));
        settings.MapPut("/payroll", async (PayrollPolicy policy, ISettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SavePayrollAsync(policy, ct);
            return Results.NoContent();
        });
        settings.MapGet("/punch-clock", (ISettingsEditor editor, CancellationToken ct) => editor.GetPunchClockAsync(ct));
        settings.MapPut("/punch-clock", async (PunchClockSettings clock, ISettingsEditor editor, CancellationToken ct) =>
        {
            await editor.SavePunchClockAsync(clock, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
