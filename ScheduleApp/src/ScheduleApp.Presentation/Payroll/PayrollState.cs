using System.Reactive.Subjects;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Payroll;

/// <summary>What the payroll's workbook is made of.</summary>
public sealed record PayrollSheet(PayrollGroup Group, IReadOnlyList<PayrollResult> Results, IReadOnlyList<EmployeeListItem> Employees, IReadOnlyList<DepartmentDetail> Departments);

/// <summary>What the payslips are printed from.</summary>
public sealed record PayslipPrint(string Company, string Title, IReadOnlyList<PayrollResult> Results, DateTime PrintedAt);

/// <summary>What the Payroll screen asks the server.</summary>
public sealed record PayrollServices(IPayrollQueries Queries, IPayrollEditor Editor, IEmployeeQueries Employees, ISettingsEditor Settings);

/// <summary>
/// The Payroll screen: a payroll group picked from those saved, those paid in it with their net pay down the left, and the
/// payslip of the one picked beside them. The lines of a payslip that aren't worked out are typed in it, each saved as it's
/// left; everything else is worked out from the attendance each time it's shown.
/// </summary>
public sealed class PayrollState : ScreenState, IPrintScreen, IDisposable
{
    private readonly CurrentUserState _user;
    private readonly IPayrollQueries _queries;
    private readonly IPayrollEditor _editor;
    private readonly IEmployeeQueries _employees;
    private readonly ISettingsEditor _settings;
    private readonly TimeProvider _clock;
    private readonly Subject<(PayrollGroup Group, int Pin)?> _asked = new();

    public PayrollState(
        PayrollServices services, PayrollRunState run, PayrollNewcomersState newcomers, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        (_queries, _editor, _employees, _settings) = services;
        (Run, Newcomers, _user, _clock) = (run, newcomers, user, clock);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        NewCommand = new ScreenCommand(Run.OpenAsync);
        DeleteCommand = new ScreenCommand(DeleteAsync, () => Group is not null);
        AddStaffCommand = new ScreenCommand(() => RunSafelyAsync(() => Newcomers.OpenAsync(Group!)), () => Group is not null);
        PrintCommand = new ScreenCommand(() => RunSafelyAsync(() => PrintAsync([Slip!.Result])), () => Slip is not null);
        PrintAllCommand = new ScreenCommand(() => RunSafelyAsync(() => PrintAsync([.. Results])), () => Results.Count > 0);
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(ExportAsync), () => Results.Count > 0);
        LoadLatest(_asked, ReadSlipAsync);
        Run.Saved += OnRunSaved;
        Newcomers.Added += OnAdded;
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand NewCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    public ScreenCommand AddStaffCommand { get; }

    public ScreenCommand PrintCommand { get; }

    public ScreenCommand PrintAllCommand { get; }

    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: where the workbook was saved; null when it wasn't.</summary>
    public Interaction<PayrollSheet, string?> SaveWorkbook { get; } = new();

    /// <summary>Has the page show the payslips to print.</summary>
    public Interaction<PayslipPrint, bool> ShowPayslips { get; } = new();

    public PayrollRunState Run { get; }

    public PayrollNewcomersState Newcomers { get; }

    public bool MayEdit => _user.CanEdit(AccessArea.Payroll);

    /// <summary>The groups kept, the latest period first.</summary>
    public TableRows<PayrollGroup> Groups { get; } = [];

    /// <summary>The one shown; null for none.</summary>
    public PayrollGroup? Group { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>Those paid in it, by name.</summary>
    public TableRows<PayrollResult> Results { get; } = [];

    /// <summary>The payslip of the one picked, with their days.</summary>
    public Payslip? Slip { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public Task OpenGroupAsync(PayrollGroup? group) => RunSafelyAsync(async () =>
    {
        Group = group;
        Slip = null;
        Results.ReplaceWith([]);
        await ReadGroupAsync(null);
    });

    public void Pick(PayrollResult result)
    {
        if (Group is { } group)
        {
            _asked.OnNext((group, result.EmployeeId));
        }
    }

    /// <summary>Types the amount of a type that has one; an emptied box of a contribution takes its line away.</summary>
    public Task SetAmountAsync(PayrollAdjustmentGroup line, decimal? amount) => RunSafelyAsync(async () =>
    {
        if (Slip is not { Result: var slip } || amount == line.SingleValueAmount)
        {
            return;
        }

        if (amount is null && !line.Type.BlankAmountMeansZero())
        {
            if (line.Adjustments is [var kept, ..])
            {
                await _editor.DeleteLineAsync(kept.Id, CancellationToken.None);
            }
        }
        else
        {
            await _editor.SaveLineAsync(new(null, 0, slip.EmployeeId, slip.PeriodStart, slip.PeriodEnd, line.Type, amount ?? 0, null), CancellationToken.None);
        }

        await RefreshAsync(slip);
    });

    /// <summary>Adds an itemised line, or saves one that's typed over.</summary>
    public Task SaveLineAsync(PayrollAdjustmentType type, PayrollAdjustment? line, string description, decimal amount) => RunSafelyAsync(async () =>
    {
        if (Slip is not { Result: var slip } || (line is not null && line.Description == description && line.Amount == amount))
        {
            return;
        }

        await _editor.SaveLineAsync(
            new(line is null ? Guid.NewGuid() : null, line?.Id ?? 0, slip.EmployeeId, slip.PeriodStart, slip.PeriodEnd, type, amount, description), CancellationToken.None);
        await RefreshAsync(slip);
    });

    public Task DeleteLineAsync(PayrollAdjustment line) => RunWithConfirmationAsync(
        $"Delete {(line.Description.Length > 0 ? line.Description : line.Type.ToText())}, {line.Amount:N2}?",
        async () =>
        {
            await _editor.DeleteLineAsync(line.Id, CancellationToken.None);
            if (Slip is { Result: var slip })
            {
                await RefreshAsync(slip);
            }
        });

    /// <summary>Leaves the period's undertime out of the deductions, or puts it back.</summary>
    public Task SetUndertimeLeftOutAsync(bool isLeftOut) => RunSafelyAsync(async () =>
    {
        if (Slip is { Result: var slip })
        {
            await _editor.SetUndertimeAsync(new(slip.EmployeeId, slip.PeriodStart, slip.PeriodEnd, isLeftOut), CancellationToken.None);
            await RefreshAsync(slip);
        }
    });

    public Task RemoveAsync(PayrollResult result) => RunWithConfirmationAsync(
        $"Take {result.EmployeeName} out of {Group?.Label}? Their payroll lines stay.",
        async () =>
        {
            if (Group is { } group)
            {
                await _editor.RemoveFromGroupAsync(group.Id, result.EmployeeId, CancellationToken.None);
                await LoadAsync();
            }
        });

    public void Dispose()
    {
        Run.Saved -= OnRunSaved;
        Newcomers.Added -= OnAdded;
        _asked.Dispose();
    }

    private async Task LoadAsync()
    {
        var (groups, shown) = (await _queries.ListGroupsAsync(CancellationToken.None), Group?.Id);
        Groups.ReplaceWith(groups.OrderByDescending(g => g.From).ThenByDescending(g => g.Id));
        Group = Groups.FirstOrDefault(g => g.Id == shown);
        await ReadGroupAsync(Slip?.Result.EmployeeId);
    }

    private async Task ReadGroupAsync(int? pin)
    {
        if (Group is not { } group)
        {
            Results.ReplaceWith([]);
            Slip = null;
            return;
        }

        IReadOnlyList<PayrollResult> results = group.Pins.Count == 0 ? [] : await _queries.ComputeAsync(new(group.From, group.To, group.Pins), CancellationToken.None);
        if (Group != group)
        {
            return;
        }

        Results.ReplaceWith(results.OrderBy(r => r.EmployeeName, StringComparer.CurrentCultureIgnoreCase));
        var shown = Results.FirstOrDefault(r => r.EmployeeId == pin) ?? Results.FirstOrDefault();
        _asked.OnNext(shown is null ? null : (group, shown.EmployeeId));
    }

    private async Task ReadSlipAsync((PayrollGroup Group, int Pin)? asked, CancellationToken cancellationToken)
    {
        if (asked is not var (group, pin))
        {
            Slip = null;
            return;
        }

        var slip = await _queries.GetPayslipAsync(pin, group.From, group.To, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Show(slip);
    }

    private async Task RefreshAsync(PayrollResult slip)
    {
        var fresh = await _queries.GetPayslipAsync(slip.EmployeeId, slip.PeriodStart, slip.PeriodEnd, CancellationToken.None);
        if (Slip?.Result.EmployeeId == slip.EmployeeId && Slip.Result.PeriodStart == slip.PeriodStart && Slip.Result.PeriodEnd == slip.PeriodEnd)
        {
            Show(fresh);
        }
    }

    // The net pay down the left is the payslip's, which may be the newer.
    private void Show(Payslip slip)
    {
        Slip = slip;
        for (var i = 0; i < Results.Count; i++)
        {
            if (Results[i].EmployeeId == slip.Result.EmployeeId)
            {
                Results[i] = slip.Result;
            }
        }
    }

    private void OnRunSaved(int id) => _ = RunSafelyAsync(async () =>
    {
        await LoadAsync();
        if (Groups.FirstOrDefault(g => g.Id == id) is { } saved)
        {
            Group = saved;
            await ReadGroupAsync(null);
            SuccessMessage = $"{saved.Label} saved.";
        }
    });

    private Task DeleteAsync() => RunWithConfirmationAsync(
        $"Delete the payroll group {Group?.Label}? The payroll lines entered for the period stay.",
        async () =>
        {
            if (Group is { } group)
            {
                await _editor.DeleteGroupAsync(group.Id, CancellationToken.None);
                Group = null;
                await LoadAsync();
                SuccessMessage = $"{group.Label} deleted.";
            }
        });

    private void OnAdded(int count) => _ = RunSafelyAsync(async () =>
    {
        await LoadAsync();
        SuccessMessage = count switch { 0 => "They're all in it already.", 1 => "1 employee added.", _ => $"{count} employees added." };
    });

    private async Task PrintAsync(IReadOnlyList<PayrollResult> results)
    {
        var policy = await _settings.GetPayrollAsync(CancellationToken.None);
        await ShowPayslips.Handle(new(policy.CompanyName, Group?.Label ?? string.Empty, results, _clock.GetLocalNow().DateTime));
    }

    private async Task ExportAsync()
    {
        if (Group is not { } group)
        {
            return;
        }

        var (employees, departments) = (_employees.ListAsync(withBlacklisted: true, CancellationToken.None), _employees.ListDepartmentsAsync(CancellationToken.None));
        await Task.WhenAll(employees, departments);
        if (await SaveWorkbook.Handle(new(group, [.. Results], await employees, await departments)) is { } path)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)}.";
        }
    }
}
