using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>A manual entry as its form starts.</summary>
/// <param name="Id">0 for a new one.</param>
/// <param name="Pin">Whose; null to be picked.</param>
/// <param name="Name">Their name, with <paramref name="Pin"/>.</param>
/// <param name="IsDayFixed">Whether it's for that day: a time past midnight is put on the next by <paramref name="PlaceTime"/>.</param>
/// <param name="PlaceTime">The date and time a typed time stands for; null for the time of the day in the form.</param>
public sealed record ManualEntryDraft(
    int Id, int? Pin, string? Name, DateOnly Date, TimeOnly? Time, int PunchType, string? Reason, bool IsDayFixed = false, Func<TimeOnly, DateTime>? PlaceTime = null);

/// <summary>
/// The form a punch the clock hasn't got is typed in, the same wherever one is added or corrected: the calendar, the
/// attendance report, the punches of a day and the list of the entries.
/// </summary>
public sealed class ManualEntryState : ScreenState
{
    private readonly IPunchEditor _editor;
    private readonly IEmployeeQueries _employees;
    private TaskCompletionSource<ManualEntryRequest?>? _answer;
    private Guid? _key;

    public ManualEntryState(IPunchEditor editor, IEmployeeQueries employees, ILogger logger)
        : base(logger)
    {
        (_editor, _employees) = (editor, employees);
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => Draft is not null);
        CloseCommand = ScreenCommand.Of(() => Close(null));
    }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand CloseCommand { get; }

    /// <summary>What the form started from; null while it's closed.</summary>
    public ManualEntryDraft? Draft { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>Who it may be for, when the draft doesn't say.</summary>
    public IReadOnlyList<EmployeeListItem> Employees { get; private set; } = [];

    public EmployeeListItem? Employee { get; set => RaiseAndSetIfChanged(ref field, value); }

    public DateOnly? Date { get; set => RaiseAndSetIfChanged(ref field, value); }

    public TimeOnly? Time { get; set => RaiseAndSetIfChanged(ref field, value); }

    public int PunchType { get; set => RaiseAndSetIfChanged(ref field, value); }

    public string Reason { get; set => RaiseAndSetIfChanged(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>Opens the form, and waits for it: what was saved, with its Id; null when nothing was.</summary>
    public async Task<ManualEntryRequest?> AskAsync(ManualEntryDraft draft)
    {
        Close(null);
        ErrorMessage = null;
        Employees = draft.Pin is null ? await _employees.ListAsync(withBlacklisted: false, CancellationToken.None) : [];
        (Employee, Date, Time, PunchType, Reason) = (null, draft.Date, draft.Time, draft.PunchType, draft.Reason ?? string.Empty);
        _key = draft.Id == 0 ? Guid.NewGuid() : null;
        var answer = _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Draft = draft;
        return await answer.Task;
    }

    private async Task SaveAsync()
    {
        if (Draft is not { } draft)
        {
            return;
        }

        var pin = draft.Pin ?? Employee?.Pin ?? throw new BusinessRuleException("Pick whose punch it is.");
        var date = Date ?? throw new BusinessRuleException("Give the entry a date.");
        var time = Time ?? throw new BusinessRuleException("Give the entry a time.");
        var request = new ManualEntryRequest(
            _key, draft.Id, pin, draft.PlaceTime?.Invoke(time) ?? date.ToDateTime(time), PunchType,
            Reason.Trim().Length > 0 ? Reason.Trim() : PunchTypeLabel.ToText(PunchType));
        Close(request with { Id = await _editor.SaveManualAsync(request, CancellationToken.None) });
    }

    private void Close(ManualEntryRequest? saved)
    {
        Draft = null;
        Interlocked.Exchange(ref _answer, null)?.TrySetResult(saved);
    }
}
