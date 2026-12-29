using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Endpoints;

/// <summary>The attendance, the punches behind it, and the clocks they come from.</summary>
internal static class AttendanceEndpoints
{
    public static IEndpointRouteBuilder MapAttendance(this IEndpointRouteBuilder endpoints)
    {
        var attendance = endpoints.MapGroup("/api/v1/attendance").RequireAuthorization();
        attendance.MapPost("/compute", (AttendanceRequest request, IAttendanceQueries queries, CancellationToken ct) => queries.GetAsync(request, ct));
        attendance.MapPost("/punches", (AttendanceRequest request, IAttendanceQueries queries, CancellationToken ct) => queries.ListPunchesAsync(request, ct));
        attendance.MapPost("/punches/import", (PunchImportRequest request, IPunchEditor editor, CancellationToken ct) => editor.ImportFileAsync(request, ct));
        attendance.MapGet("/days/{pin:int}/{date}", (int pin, DateOnly date, IAttendanceQueries queries, CancellationToken ct) => queries.GetPunchDayAsync(pin, date, ct));
        attendance.MapPost("/pairings", async (PairingSaveRequest request, IPunchEditor editor, CancellationToken ct) =>
        {
            await editor.SavePairingAsync(request, ct);
            return Results.NoContent();
        });
        attendance.MapDelete("/pairings/{pin:int}/{date}", async (int pin, DateOnly date, IPunchEditor editor, CancellationToken ct) =>
        {
            await editor.ResetPairingAsync(pin, date, ct);
            return Results.NoContent();
        });
        attendance.MapPost("/manual", async (ManualEntryRequest request, IPunchEditor editor, CancellationToken ct) => new IdResult(await editor.SaveManualAsync(request, ct)));
        attendance.MapDelete("/manual/{id:int}", async (int id, IPunchEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteManualAsync(id, ct);
            return Results.NoContent();
        });
        attendance.MapPost("/manual/import", (ManualEntryImportRequest request, IPunchEditor editor, CancellationToken ct) => editor.ImportManualAsync(request, ct));

        var clocks = endpoints.MapGroup("/api/v1/punch-clocks").RequireAuthorization();
        clocks.MapGet("", (IPunchClocks desk, CancellationToken ct) => desk.GetStatusAsync(ct));
        clocks.MapPost("/fetch", (IPunchClocks desk, CancellationToken ct) => desk.FetchAsync(ct));
        clocks.MapPost("/commands", async (PunchClockCommand command, IPunchClocks desk, CancellationToken ct) =>
        {
            await desk.SendAsync(command, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
