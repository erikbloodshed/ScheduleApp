using System.Globalization;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Shared;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Payroll;

/// <summary>
/// The three steps of a new payroll, in a dialog: the period and what it's called, who's paid, and what each comes to, which
/// is saved as a payroll group.
/// </summary>
public sealed class PayrollRunState : ScreenState
{
    public const int PeriodStep = 0;
    public const int StaffStep = 1;
    public const int ReviewStep = 2;

    private readonly IPayrollQueries _queries;
    private readonly IPayrollEditor _editor;
    private string _offeredLabel = string.Empty;
    private Guid _key;

    public PayrollRunState(IPayrollQueries queries, IPayrollEditor editor, IEmployeeQueries employees, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        (_queries, _editor) = (queries, editor);
        Staff = new StaffPicker(employees);
        Period = new PeriodPart(clock);
        Period.Changed += OfferLabel;
        NextCommand = new ScreenCommand(() => RunSafelyAsync(NextAsync), () => Step switch
        {
            PeriodStep => Label.Trim().Length > 0,
            StaffStep => Staff.Ticked.Count > 0,
            _ => false,
        });
        BackCommand = ScreenCommand.Of(() => Step--, () => Step > PeriodStep);
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => Step == ReviewStep && Results.Count > 0);
        CloseCommand = ScreenCommand.Of(() => IsOpen = false);
    }

    /// <summary>Raised with the new group's Id once it's saved.</summary>
    public event Action<int>? Saved;

    public ScreenCommand NextCommand { get; }

    public ScreenCommand BackCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand CloseCommand { get; }

    public StaffPicker Staff { get; }

    public PeriodPart Period { get; }

    public TableRows<PayrollResult> Results { get; } = [];

    public bool IsOpen { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public int Step { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>What the group is called: the period, until something else is typed.</summary>
    public string Label { get; set => RaiseAndSetIfChanged(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>Starts over at the first step, with everyone ticked.</summary>
    public Task OpenAsync() => RunSafelyAsync(async () =>
    {
        await Staff.LoadAsync(CancellationToken.None);
        Staff.Search = string.Empty;
        Staff.TickPins(Staff.Employees.Select(e => e.Pin));
        Results.ReplaceWith([]);
        _key = Guid.NewGuid();
        Label = _offeredLabel = LabelOf(Period.From, Period.To);
        Step = PeriodStep;
        IsOpen = true;
    });

    /// <summary>"December 1-15, 2026"; "Dec 26 - Jan 10, 2027" over two months.</summary>
    public static string LabelOf(DateOnly from, DateOnly to)
    {
        var format = from.Year != to.Year ? "{0:MMM d, yyyy} - {1:MMM d, yyyy}" : from.Month != to.Month ? "{0:MMM d} - {1:MMM d, yyyy}" : "{0:MMMM d}-{1:%d}, {1:yyyy}";
        return string.Format(CultureInfo.CurrentCulture, format, from, to);
    }

    private void OfferLabel()
    {
        var offered = LabelOf(Period.From, Period.To);
        if (Label == _offeredLabel)
        {
            Label = offered;
        }

        _offeredLabel = offered;
    }

    private async Task NextAsync()
    {
        if (Step == PeriodStep)
        {
            PeriodRules.EnsureValid(Period.From, Period.To);
            Step = StaffStep;
            return;
        }

        Results.ReplaceWith([]);
        Results.ReplaceWith((await _queries.ComputeAsync(new(Period.From, Period.To, [.. Staff.Ticked.Select(e => e.Pin)]), CancellationToken.None))
            .OrderBy(r => r.EmployeeName, StringComparer.CurrentCultureIgnoreCase));
        Step = ReviewStep;
    }

    private async Task SaveAsync()
    {
        if (Results.Count == 0)
        {
            throw new BusinessRuleException("Pick who's paid.");
        }

        var id = await _editor.CreateGroupAsync(new(_key, Label.Trim(), Period.From, Period.To, [.. Results.Select(r => r.EmployeeId)]), CancellationToken.None);
        IsOpen = false;
        Saved?.Invoke(id);
    }
}
