using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Payroll;

/// <summary>The pay, worked out from the attendance as it's saved now, for who may see Payroll.</summary>
public interface IPayrollQueries
{
    /// <summary>These employees' pay, by name. One deleted since is left out.</summary>
    Task<IReadOnlyList<PayrollResult>> ComputeAsync(PayrollRequest request, CancellationToken cancellationToken);

    Task<Payslip> GetPayslipAsync(int pin, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The payroll groups, newest first.</summary>
    Task<IReadOnlyList<PayrollGroup>> ListGroupsAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPayrollQueries"/>
internal sealed class PayrollQueries(
    IUnitOfWork unitOfWork,
    AttendanceReader attendance,
    IEmployeeRepository employees,
    IPayrollRepository payroll,
    IHolidayRepository holidays,
    ISettingsRepository settings,
    ICurrentUser current) : IPayrollQueries
{
    public async Task<IReadOnlyList<PayrollResult>> ComputeAsync(PayrollRequest request, CancellationToken cancellationToken) =>
        [.. (await ComputeWithDaysAsync(request.Pins, request.From, request.To, cancellationToken)).Select(p => p.Result)];

    public async Task<Payslip> GetPayslipAsync(int pin, DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await ComputeWithDaysAsync([pin], from, to, cancellationToken) is [var payslip]
            ? payslip
            : throw new BusinessRuleException("That employee isn't there any more. They may have been deleted on another PC.");

    public async Task<IReadOnlyList<PayrollGroup>> ListGroupsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Payroll);
        return [.. (await payroll.ListRunsAsync(cancellationToken)).Select(r =>
            new PayrollGroup(r.Id, r.Label, r.PeriodStart, r.PeriodEnd, r.CreatedAt, r.CreatedBy, [.. r.Employees.Select(e => e.EmployeeId)]))];
    }

    private async Task<IReadOnlyList<Payslip>> ComputeWithDaysAsync(
        IReadOnlyCollection<int> pins, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Payroll);
        PeriodRules.EnsureValid(from, to);
        var paid = await employees.ListByPinsAsync(pins, cancellationToken);
        var policy = await settings.GetPayrollPolicyAsync(cancellationToken);
        var listed = await holidays.ListAsync(PayrollCalculator.HolidaysFrom(from), to, cancellationToken);
        var days = (await attendance.ReadAsync(PayrollCalculator.AttendanceFrom(from, to, listed), to, pins, cancellationToken)).Summaries.ToLookup(s => s.EmployeeId);
        var lines = await payroll.ListAdjustmentsAsync(pins, from, to, cancellationToken);
        if (UsualLinesFor(lines).Count > 0)
        {
            // Read again within the save, as another PC may have opened the same period meanwhile.
            lines = await unitOfWork.RunAsync(
                async () =>
                {
                    foreach (var line in UsualLinesFor(await payroll.ListAdjustmentsAsync(pins, from, to, cancellationToken)))
                    {
                        await payroll.SaveAdjustmentAsync(line, cancellationToken);
                    }

                    return await payroll.ListAdjustmentsAsync(pins, from, to, cancellationToken);
                },
                cancellationToken);
        }

        var linesOf = lines.ToLookup(l => l.EmployeeId);
        var waived = await payroll.ListWaivedAsync(pins, from, to, cancellationToken);
        return [.. paid.Select(employee =>
        {
            AttendanceSummary[] own = [.. days[employee.Pin]];
            return new Payslip(
                PayrollCalculator.Calculate(
                    employee, policy, own, [.. linesOf[employee.Pin]], from, to, waived.Contains(employee.Pin), listed),
                [.. own.Where(d => d.ShiftDate >= from)]);
        })];

        IReadOnlyList<PayrollAdjustment> UsualLinesFor(IReadOnlyList<PayrollAdjustment> saved)
        {
            var savedOf = saved.ToLookup(l => l.EmployeeId);
            return [.. paid.SelectMany(employee => UsualLines.ChangesFor(
                employee, policy, [.. days[employee.Pin]], [.. savedOf[employee.Pin]], from, to, listed))];
        }
    }
}
