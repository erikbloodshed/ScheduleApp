using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Endpoints;

/// <summary>The pay, the lines entered for it, and the payroll groups.</summary>
internal static class PayrollEndpoints
{
    public static IEndpointRouteBuilder MapPayroll(this IEndpointRouteBuilder endpoints)
    {
        // A POST: the first look at a period enters each employee's usual lines (docs/adr/0019).
        var payroll = endpoints.MapGroup("/api/v1/payroll").RequireAuthorization();
        payroll.MapPost("/compute", (PayrollRequest request, IPayrollQueries queries, CancellationToken ct) => queries.ComputeAsync(request, ct));
        payroll.MapPost("/payslips/{pin:int}/{from}/{to}", (int pin, DateOnly from, DateOnly to, IPayrollQueries queries, CancellationToken ct) => queries.GetPayslipAsync(pin, from, to, ct));
        payroll.MapPost("/lines", async (PayrollLineRequest request, IPayrollEditor editor, CancellationToken ct) => new IdResult(await editor.SaveLineAsync(request, ct)));
        payroll.MapDelete("/lines/{id:int}", async (int id, IPayrollEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteLineAsync(id, ct);
            return Results.NoContent();
        });
        payroll.MapPost("/undertime", async (UndertimeRequest request, IPayrollEditor editor, CancellationToken ct) =>
        {
            await editor.SetUndertimeAsync(request, ct);
            return Results.NoContent();
        });

        var groups = endpoints.MapGroup("/api/v1/payroll-groups").RequireAuthorization();
        groups.MapGet("", (IPayrollQueries queries, CancellationToken ct) => queries.ListGroupsAsync(ct));
        groups.MapPost("", async (PayrollGroupRequest request, IPayrollEditor editor, CancellationToken ct) => new IdResult(await editor.CreateGroupAsync(request, ct)));
        groups.MapPost("/{id:int}/employees", async (int id, PayrollGroupMembers members, IPayrollEditor editor, CancellationToken ct) =>
            new CountResult(await editor.AddToGroupAsync(id, members, ct)));
        groups.MapDelete("/{id:int}/employees/{pin:int}", async (int id, int pin, IPayrollEditor editor, CancellationToken ct) =>
        {
            await editor.RemoveFromGroupAsync(id, pin, ct);
            return Results.NoContent();
        });
        groups.MapDelete("/{id:int}", async (int id, IPayrollEditor editor, CancellationToken ct) =>
        {
            await editor.DeleteGroupAsync(id, ct);
            return Results.NoContent();
        });
        return endpoints;
    }
}
