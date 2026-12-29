using ScheduleApp.Client.Connection;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Client.Employees;

/// <summary>IEmployeeQueries over the wire: <c>/api/v1/employees</c> and <c>/api/v1/departments</c>.</summary>
public sealed class EmployeeQueriesClient(ServerConnection server) : IEmployeeQueries
{
    public Task<IReadOnlyList<EmployeeListItem>> ListAsync(bool withBlacklisted, CancellationToken cancellationToken) =>
        server.GetAsync($"/api/v1/employees?withBlacklisted={(withBlacklisted ? "true" : "false")}", StaffWireJson.Default.IReadOnlyListEmployeeListItem, cancellationToken);

    public Task<IReadOnlyList<DepartmentDetail>> ListDepartmentsAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/departments", StaffWireJson.Default.IReadOnlyListDepartmentDetail, cancellationToken);

    public Task<EmployeeDetail> GetAsync(int id, CancellationToken cancellationToken) =>
        server.GetAsync(FormattableString.Invariant($"/api/v1/employees/{id}"), StaffWireJson.Default.EmployeeDetail, cancellationToken);
}

/// <summary>IEmployeeEditor over the wire: <c>/api/v1/employees</c> and <c>/api/v1/departments</c>.</summary>
public sealed class EmployeeEditorClient(ServerConnection server) : IEmployeeEditor
{
    public async Task<int> SaveAsync(EmployeeSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/employees", request, StaffWireJson.Default.EmployeeSaveRequest, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task SetBlacklistedAsync(int id, bool isBlacklisted, CancellationToken cancellationToken) =>
        server.PostAsync(
            FormattableString.Invariant($"/api/v1/employees/{id}/blacklist"), new BlacklistRequest(isBlacklisted), StaffWireJson.Default.BlacklistRequest, cancellationToken);

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/employees/{id}"), cancellationToken);

    public async Task<int> ImportAsync(EmployeeImportRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/employees/import", request, StaffWireJson.Default.EmployeeImportRequest, WireJson.Default.CountResult, cancellationToken)).Count;

    public async Task<int> SaveDepartmentAsync(DepartmentDetail department, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/departments", department, StaffWireJson.Default.DepartmentDetail, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteDepartmentAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/departments/{id}"), cancellationToken);
}

/// <summary>IScheduleQueries over the wire: <c>/api/v1/schedule/list</c>.</summary>
public sealed class ScheduleQueriesClient(ServerConnection server) : IScheduleQueries
{
    public Task<IReadOnlyList<ScheduleDay>> ListAsync(ScheduleRequest request, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/schedule/list", request, StaffWireJson.Default.ScheduleRequest, StaffWireJson.Default.IReadOnlyListScheduleDay, cancellationToken);
}

/// <summary>IScheduleEditor over the wire: <c>/api/v1/schedule</c>.</summary>
public sealed class ScheduleEditorClient(ServerConnection server) : IScheduleEditor
{
    public async Task<int> ApplyAsync(ScheduleApplyRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/schedule/apply", request, StaffWireJson.Default.ScheduleApplyRequest, WireJson.Default.CountResult, cancellationToken)).Count;

    public async Task<int> ClearAsync(ScheduleClearRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/schedule/clear", request, StaffWireJson.Default.ScheduleClearRequest, WireJson.Default.CountResult, cancellationToken)).Count;

    public async Task<int> ImportAsync(ScheduleImportRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/schedule/import", request, StaffWireJson.Default.ScheduleImportRequest, WireJson.Default.CountResult, cancellationToken)).Count;
}

/// <summary>IHolidayEditor over the wire: <c>/api/v1/holidays</c>.</summary>
public sealed class HolidayEditorClient(ServerConnection server) : IHolidayEditor
{
    public Task<IReadOnlyList<HolidayDetail>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/holidays", StaffWireJson.Default.IReadOnlyListHolidayDetail, cancellationToken);

    public async Task<int> SaveAsync(HolidayDetail holiday, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/holidays", holiday, StaffWireJson.Default.HolidayDetail, WireJson.Default.IdResult, cancellationToken)).Id;

    public Task DeleteAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync(FormattableString.Invariant($"/api/v1/holidays/{id}"), cancellationToken);
}
