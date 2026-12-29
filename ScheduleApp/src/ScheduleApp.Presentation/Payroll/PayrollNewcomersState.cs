using ScheduleApp.Presentation.Employees;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Payroll;

/// <summary>The dialog that adds employees to a payroll group: those not in it, ticked.</summary>
public sealed class PayrollNewcomersState : ScreenState
{
    private readonly IPayrollEditor _editor;
    private PayrollGroup? _group;

    public PayrollNewcomersState(IPayrollEditor editor, IEmployeeQueries employees, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        Staff = new StaffPicker(employees);
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => Staff.Ticked.Count > 0);
        CloseCommand = ScreenCommand.Of(() => IsOpen = false);
    }

    /// <summary>Raised with how many were added.</summary>
    public event Action<int>? Added;

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand CloseCommand { get; }

    public StaffPicker Staff { get; }

    public bool IsOpen { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public string Title => $"Add to {_group?.Label}";

    public async Task OpenAsync(PayrollGroup group)
    {
        _group = group;
        await Staff.LoadAsync(CancellationToken.None, except: group.Pins);
        Staff.Search = string.Empty;
        Staff.ClearTicks();
        ErrorMessage = null;
        IsOpen = true;
    }

    private async Task SaveAsync()
    {
        if (_group is { } group)
        {
            var added = await _editor.AddToGroupAsync(group.Id, new([.. Staff.Ticked.Select(e => e.Pin)]), CancellationToken.None);
            IsOpen = false;
            Added?.Invoke(added);
        }
    }
}
