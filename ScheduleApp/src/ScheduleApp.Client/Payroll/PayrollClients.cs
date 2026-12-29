using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Client.Connection;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Client.Payroll;

/// <summary>IPayrollQueries over the wire: <c>/api/v1/payroll</c> and <c>/api/v1/payroll-groups</c>.</summary>
public sealed class PayrollQueriesClient(ServerConnection server) : IPayrollQueries
{
    public Task<IReadOnlyList<PayrollResult>> ComputeAsync(PayrollRequest request, CancellationToken cancellationToken) =>
        server.PostAsync(
            "/api/v1/payroll/compute", request, PayrollWireJson.Default.PayrollRequest, PayrollWireJson.Default.IReadOnlyListPayrollResult, cancellationToken);

    public Task<Payslip> GetPayslipAsync(int pin, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        server.PostAsync(
            FormattableString.Invariant($"/api/v1/payroll/payslips/{pin}/{from:yyyy-MM-dd}/{to:yyyy-MM-dd}"),
            new TextResult(string.Empty), WireJson.Default.TextResult, PayrollWireJson.Default.Payslip, cancellationToken);

    public Task<IReadOnlyList<PayrollGroup>> ListGroupsAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/payroll-groups", PayrollWireJson.Default.IReadOnlyListPayrollGroup, cancellationToken);
}

/// <summary>IPayrollEditor over the wire: <c>/api/v1/payroll</c> and <c>/api/v1/payroll-groups</c>.</summary>
public sealed class PayrollEditorClient(ServerConnection server) : IPayrollEditor
{
    public async Task<int> SaveLineAsync(PayrollLineRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/payroll/lines", request, PayrollWireJson.Default.PayrollLineRequest, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteLineAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/payroll/lines/{id}"), cancellationToken);

    public Task SetUndertimeAsync(UndertimeRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/payroll/undertime", request, PayrollWireJson.Default.UndertimeRequest, cancellationToken);

    public async Task<int> CreateGroupAsync(PayrollGroupRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/payroll-groups", request, PayrollWireJson.Default.PayrollGroupRequest, WireJson.Default.IdResult, cancellationToken)).Id;

    public async Task<int> AddToGroupAsync(int id, PayrollGroupMembers members, CancellationToken cancellationToken) =>
        (await server.PostAsync(
            FormattableString.Invariant($"/api/v1/payroll-groups/{id}/employees"), members, PayrollWireJson.Default.PayrollGroupMembers, WireJson.Default.CountResult,
            cancellationToken)).Count;

    public Task RemoveFromGroupAsync(int id, int pin, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/payroll-groups/{id}/employees/{pin}"), cancellationToken);

    public Task DeleteGroupAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/payroll-groups/{id}"), cancellationToken);
}
