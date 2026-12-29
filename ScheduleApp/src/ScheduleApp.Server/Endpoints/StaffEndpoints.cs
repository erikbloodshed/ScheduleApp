using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Endpoints;

/// <summary>The employees and departments, their scheduled days, and the holidays.</summary>
internal static class StaffEndpoints
{
    public static IEndpointRouteBuilder MapStaff(this IEndpointRouteBuilder endpoints)
    {
        var employees = endpoints.MapGroup("/api/v1/employees").RequireAuthorization();
        employees.MapGet("", (bool? withBlacklisted, IEmployeeQueries queries, CancellationToken ct) => queries.ListAsync(withBlacklisted ?? false, ct));
        employees.MapGet("/{id:int}", (int id, IEmployeeQueries queries, CancellationToken ct) => queries.GetAsync(id, ct));
        employees.MapPost("", async (EmployeeSaveRequest request, IEmployeeEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(request, ct)));
        employees.MapPost("/{id:int}/blacklist", async (int id, BlacklistRequest request, IEmployeeEditor editor, CancellationToken ct) =>
        {
            await editor.SetBlacklistedAsync(id, request.IsBlacklisted, ct);
            return Results.NoContent();
        });
        employees.MapDelete("/{id:int}", async (int id, IEmployeeEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        employees.MapPost("/import", async (EmployeeImportRequest request, IEmployeeEditor editor, CancellationToken ct) => new CountResult(await editor.ImportAsync(request, ct)));

        var departments = endpoints.MapGroup("/api/v1/departments").RequireAuthorization();
        departments.MapGet("", (IEmployeeQueries queries, CancellationToken ct) => queries.ListDepartmentsAsync(ct));
        departments.MapPost("", async (DepartmentDetail department, IEmployeeEditor editor, CancellationToken ct) => new IdResult(await editor.SaveDepartmentAsync(department, ct)));
        departments.MapDelete("/{id:int}", async (int id, IEmployeeEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteDepartmentAsync(id, ct);
            return Results.NoContent();
        });

        // Asked with a POST, as whose schedule can be a list longer than an address may be.
        var schedule = endpoints.MapGroup("/api/v1/schedule").RequireAuthorization();
        schedule.MapPost("/list", (ScheduleRequest request, IScheduleQueries queries, CancellationToken ct) => queries.ListAsync(request, ct));
        schedule.MapPost("/apply", async (ScheduleApplyRequest request, IScheduleEditor editor, CancellationToken ct) => new CountResult(await editor.ApplyAsync(request, ct)));
        schedule.MapPost("/clear", async (ScheduleClearRequest request, IScheduleEditor editor, CancellationToken ct) => new CountResult(await editor.ClearAsync(request, ct)));
        schedule.MapPost("/import", async (ScheduleImportRequest request, IScheduleEditor editor, CancellationToken ct) => new CountResult(await editor.ImportAsync(request, ct)));

        var holidays = endpoints.MapGroup("/api/v1/holidays").RequireAuthorization();
        holidays.MapGet("", (IHolidayEditor editor, CancellationToken ct) => editor.ListAsync(ct));
        holidays.MapPost("", async (HolidayDetail holiday, IHolidayEditor editor, CancellationToken ct) => new IdResult(await editor.SaveAsync(holiday, ct)));
        holidays.MapDelete("/{id:int}", async (int id, IHolidayEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteAsync(id, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
