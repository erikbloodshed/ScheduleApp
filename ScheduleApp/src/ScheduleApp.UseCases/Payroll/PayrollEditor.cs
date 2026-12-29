using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.Saving;
using ScheduleApp.UseCases.Wire;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Payroll;

/// <summary>Entering what the pay takes beside the attendance, and keeping the payroll groups, for who may change Payroll.</summary>
public interface IPayrollEditor
{
    /// <summary>Enters or changes a line; its id.</summary>
    Task<int> SaveLineAsync(PayrollLineRequest request, CancellationToken cancellationToken);

    Task DeleteLineAsync(int id, CancellationToken cancellationToken);

    /// <summary>Leaves a period's undertime out of an employee's deductions, or puts it back.</summary>
    Task SetUndertimeAsync(UndertimeRequest request, CancellationToken cancellationToken);

    /// <summary>Keeps a payroll group; its id.</summary>
    Task<int> CreateGroupAsync(PayrollGroupRequest request, CancellationToken cancellationToken);

    /// <summary>Adds employees to a group; how many weren't in it yet.</summary>
    Task<int> AddToGroupAsync(int id, PayrollGroupMembers members, CancellationToken cancellationToken);

    Task RemoveFromGroupAsync(int id, int pin, CancellationToken cancellationToken);

    /// <summary>Deletes a group. The lines entered for its period stay.</summary>
    Task DeleteGroupAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPayrollEditor"/>
internal sealed class PayrollEditor(
    IPayrollRepository payroll, IEmployeeRepository employees, SaveOnce saveOnce, ICurrentUser current, IChangeFeed changes) : IPayrollEditor
{
    private const string GroupGoneText = "That payroll group isn't there any more. It may have been deleted on another PC.";

    public async Task<int> SaveLineAsync(PayrollLineRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        PeriodRules.EnsureValid(request.From, request.To);
        var single = request.Type.IsSingleValue();
        var line = new PayrollAdjustment
        {
            EmployeeId = request.Pin,
            PeriodStart = request.From,
            PeriodEnd = request.To,
            Type = request.Type,
            Amount = NumberRules.NotNegative(request.Amount, "the amount"),
            Description = single
                ? request.Type.ToText()
                : TextRules.Optional(request.Description, PayrollAdjustment.DescriptionMaxLength, "the description") ?? string.Empty,
            EnteredBy = current.User.FullName,
        };
        var id = await saveOnce.RunAsync(
            !single && request.Id == 0 ? request.Key : null,
            "payroll line",
            request,
            PayrollWireJson.Default.PayrollLineRequest,
            async made => await payroll.FindAdjustmentAsync(made, cancellationToken) is not null,
            async () =>
            {
                var saved = single ? await payroll.FindAdjustmentAsync(request.Pin, request.From, request.To, request.Type, cancellationToken)
                    : request.Id == 0 ? null
                    : await payroll.FindAdjustmentAsync(request.Id, cancellationToken)
                        ?? throw new BusinessRuleException("That line isn't there any more. It may have been deleted on another PC.");
                if (saved is null && await employees.FindByPinAsync(request.Pin, cancellationToken) is null)
                {
                    throw new BusinessRuleException($"Employee ID {request.Pin} is nobody's.");
                }

                if (saved is not null && (saved.EmployeeId, saved.PeriodStart, saved.PeriodEnd, saved.Type) != (line.EmployeeId, line.PeriodStart, line.PeriodEnd, line.Type))
                {
                    throw new BusinessRuleException("That line is of another employee, period or type.");
                }

                line.Id = saved?.Id ?? 0;
                return await payroll.SaveAdjustmentAsync(line, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.Payroll, request.Pin);
        return id;
    }

    public async Task DeleteLineAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        var line = await payroll.FindAdjustmentAsync(id, cancellationToken);
        await payroll.DeleteAdjustmentAsync(id, cancellationToken);
        changes.Published(ChangeArea.Payroll, line?.EmployeeId ?? 0);
    }

    public async Task SetUndertimeAsync(UndertimeRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        PeriodRules.EnsureValid(request.From, request.To);
        await payroll.SetWaivedAsync(request.Pin, request.From, request.To, request.IsLeftOut, cancellationToken);
        changes.Published(ChangeArea.Payroll, request.Pin);
    }

    public async Task<int> CreateGroupAsync(PayrollGroupRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        PeriodRules.EnsureValid(request.From, request.To);
        var label = TextRules.Required(request.Label, PayrollRun.LabelMaxLength, "a name for the payroll group");
        List<int> pins = [.. request.Pins.Distinct()];
        var id = await saveOnce.RunAsync(
            request.Key,
            "payroll group",
            request,
            PayrollWireJson.Default.PayrollGroupRequest,
            async made => await payroll.FindRunAsync(made, cancellationToken) is not null,
            async () =>
            {
                await EnsureKnownAsync(pins, cancellationToken);
                return await payroll.AddRunAsync(
                    new PayrollRun
                    {
                        Label = label,
                        PeriodStart = request.From,
                        PeriodEnd = request.To,
                        CreatedBy = current.User.FullName,
                        Employees = [.. pins.Select(pin => new PayrollRunEmployee { EmployeeId = pin })],
                    },
                    cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.PayrollGroups, id);
        return id;
    }

    public async Task<int> AddToGroupAsync(int id, PayrollGroupMembers members, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        await EnsureKnownAsync([.. members.Pins.Distinct()], cancellationToken);
        if (await payroll.FindRunAsync(id, cancellationToken) is null)
        {
            throw new BusinessRuleException(GroupGoneText);
        }

        var added = await payroll.AddToRunAsync(id, members.Pins, cancellationToken);
        changes.Published(ChangeArea.PayrollGroups, id);
        return added;
    }

    public async Task RemoveFromGroupAsync(int id, int pin, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        await payroll.RemoveFromRunAsync(id, pin, cancellationToken);
        changes.Published(ChangeArea.PayrollGroups, id);
    }

    public async Task DeleteGroupAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Payroll);
        await payroll.DeleteRunAsync(id, cancellationToken);
        changes.Published(ChangeArea.PayrollGroups, id);
    }

    private async Task EnsureKnownAsync(List<int> pins, CancellationToken cancellationToken)
    {
        if (pins.Count == 0)
        {
            throw new BusinessRuleException("Select at least one employee.");
        }

        if ((await employees.ListByPinsAsync(pins, cancellationToken)).Count < pins.Count)
        {
            throw new BusinessRuleException("One of those employees isn't there any more. They may have been deleted on another PC.");
        }
    }
}
