using System.Reactive.Subjects;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Attendance;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>What the calendar reads and writes through.</summary>
public sealed record ScheduleServices(
    IScheduleQueries Schedule, IScheduleEditor Editor, IHolidayEditor Holidays, IAttendanceQueries Attendance, ISettingsEditor Settings, IEmployeeQueries Employees);

/// <summary>
/// The Schedule screen: the staff down the left, and a month of the one picked beside them, each day with its schedule, its
/// holiday and what its punches came to. The days picked in it are given a schedule, for that employee or for all those ticked.
/// </summary>
public sealed class ScheduleState : ScreenState, IDisposable
{
    private readonly ScheduleServices _services;
    private readonly ManualEntryState _entry;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;
    private readonly Subject<(DateOnly Month, int? Pin)> _asked = new();
    private readonly HashSet<DateOnly> _selected = [];
    private IReadOnlyList<HolidayDetail> _holidays = [];
    private DateOnly? _anchor;

    public ScheduleState(ScheduleServices services, ManualEntryState entry, PunchDayState punches, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        (_services, _entry, Punches, _user, _clock) = (services, entry, punches, user, clock);
        Staff = new StaffPicker(services.Employees);
        Month = FirstOf(Today);
        Days = Empty();
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            await Staff.LoadAsync(CancellationToken.None);
            Ask();
        }));
        PreviousMonthCommand = ScreenCommand.Of(() => ShowMonth(Month.AddMonths(-1)));
        NextMonthCommand = ScreenCommand.Of(() => ShowMonth(Month.AddMonths(1)));
        TodayCommand = ScreenCommand.Of(() => ShowMonth(FirstOf(Today)), () => Month != FirstOf(Today));
        SetCommand = new ScreenCommand<ScheduleType?>(type => RunSafelyAsync(() => OpenApplyAsync(type)), _ => MaySet);
        ApplyCommand = new ScreenCommand(() => RunSafelyAsync(ApplyAsync), () => Applying is not null);
        CancelApplyCommand = ScreenCommand.Of(() => Applying = null);
        LeaveCommand = new ScreenCommand(() => RunSafelyAsync(() => SaveAsync(new() { ScheduleType = ScheduleType.Leave, IsPaidLeave = true })), () => MaySet);
        ClearCommand = new ScreenCommand(ClearAsync, () => MaySet);
        MarkHolidayCommand = new ScreenCommand<HolidayKind>(kind => RunSafelyAsync(() => MarkHolidayAsync(kind)), _ => MayEdit && _selected.Count == 1 && SelectedHolidays.Count == 0);
        RemoveHolidayCommand = new ScreenCommand(RemoveHolidaysAsync, () => MayEdit && SelectedHolidays.Count > 0);
        AddEntryCommand = new ScreenCommand(() => RunSafelyAsync(AddEntryAsync), () => _user.CanEdit(AccessArea.Attendance) && OneDay is not null);
        PunchesCommand = new ScreenCommand(() => Punches.OpenAsync(Shown!.Pin, OneDay!.Date), () => _user.CanView(AccessArea.Attendance) && OneDay?.Shape is not null);
        ImportCommand = new ScreenCommand(() => RunSafelyAsync(ImportAsync));
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(ExportAsync));
        LoadLatest(_asked, ReadMonthAsync);
        Staff.ChoiceChanged += Ask;
        Punches.Saved += Ask;
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand PreviousMonthCommand { get; }

    public ScreenCommand NextMonthCommand { get; }

    public ScreenCommand TodayCommand { get; }

    /// <summary>Opens the form for the days picked, at a type, or at what they are.</summary>
    public ScreenCommand<ScheduleType?> SetCommand { get; }

    public ScreenCommand ApplyCommand { get; }

    public ScreenCommand CancelApplyCommand { get; }

    /// <summary>Paid leave for the days picked, with nothing asked.</summary>
    public ScreenCommand LeaveCommand { get; }

    public ScreenCommand ClearCommand { get; }

    public ScreenCommand<HolidayKind> MarkHolidayCommand { get; }

    public ScreenCommand RemoveHolidayCommand { get; }

    public ScreenCommand AddEntryCommand { get; }

    public ScreenCommand PunchesCommand { get; }

    public ScreenCommand ImportCommand { get; }

    /// <summary>The month shown, of those chosen or of everyone, as a workbook.</summary>
    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: a holiday's name; null for none.</summary>
    public Interaction<TextPromptRequest, string?> AskName { get; } = new();

    /// <summary>Output: the rows of the workbook the user chose; null when none was.</summary>
    public Interaction<string, IReadOnlyList<ScheduleImportEmployee>?> ChooseWorkbook { get; } = new();

    /// <summary>Output: where the workbook was saved; null when it wasn't.</summary>
    public Interaction<ScheduleSheet, string?> SaveWorkbook { get; } = new();

    public StaffPicker Staff { get; }

    public PunchDayState Punches { get; }

    /// <summary>The first of the month shown.</summary>
    public DateOnly Month { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>The month's six weeks.</summary>
    public IReadOnlyList<CalendarDay> Days { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>The form over the calendar; null while it's closed.</summary>
    public ApplyScheduleState? Applying { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>Whose schedule the calendar has: no one's while any are ticked.</summary>
    public EmployeeListItem? Shown => Staff.Ticked.Count > 0 ? null : Staff.Picked;

    public string Heading => Staff.Ticked.Count switch
    {
        0 => Shown?.DisplayName ?? "Pick an employee",
        1 => "1 employee ticked",
        var ticked => $"{ticked} employees ticked",
    };

    public DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public bool MayEdit => _user.CanEdit(AccessArea.Schedule);

    /// <summary>The days picked, in order.</summary>
    public IReadOnlyList<DateOnly> SelectedDates => [.. _selected.Order()];

    public bool IsSelected(DateOnly date) => _selected.Contains(date);

    /// <summary>Whether any day picked has a schedule: there's one to edit, or remove.</summary>
    public bool SelectionHasSchedule => Days.Any(d => d.Shape is not null && _selected.Contains(d.Date));

    /// <summary>Whether the day picked, when it's one, has something about its punches to put right.</summary>
    public bool SelectionNeedsPunches => OneDay is { } day && (day.Mark is PunchStatus.Partial or PunchStatus.Absent || day.HasManualPunch);

    private bool MaySet => MayEdit && _selected.Count > 0 && Staff.Chosen.Count > 0;

    private CalendarDay? OneDay => Shown is not null && _selected.Count == 1 ? Days.FirstOrDefault(d => _selected.Contains(d.Date)) : null;

    private List<HolidayDetail> SelectedHolidays => [.. _holidays.Where(h => _selected.Contains(h.Date))];

    /// <summary>A click on a day: it alone, or with Ctrl it too, or not; with Shift, all from the last one clicked.</summary>
    public void Select(DateOnly date, bool isCtrl, bool isShift)
    {
        if (isShift && _anchor is { } from)
        {
            SelectRange(from, date);
            return;
        }

        if (!isCtrl)
        {
            _selected.Clear();
        }

        if (!isCtrl || !_selected.Remove(date))
        {
            _selected.Add(date);
        }

        _anchor = date;
        RaiseSelection();
    }

    /// <summary>All the days between two, either way round: a drag, or Shift.</summary>
    public void SelectRange(DateOnly from, DateOnly to)
    {
        _selected.Clear();
        for (var date = from < to ? from : to; date <= (from < to ? to : from); date = date.AddDays(1))
        {
            _selected.Add(date);
        }

        _anchor = from;
        RaiseSelection();
    }

    /// <summary>A right-click on a day: what's picked stays, when the day is in it.</summary>
    public void SelectForMenu(DateOnly date)
    {
        if (!_selected.Contains(date))
        {
            Select(date, isCtrl: false, isShift: false);
        }
    }

    public void ShowMonth(DateOnly month)
    {
        Month = FirstOf(month);
        _selected.Clear();
        _anchor = null;
        Days = Empty();
        RaiseSelection();
        Ask();
    }

    public void Dispose()
    {
        Staff.ChoiceChanged -= Ask;
        Punches.Saved -= Ask;
        _asked.Dispose();
    }

    private static DateOnly FirstOf(DateOnly date) => new(date.Year, date.Month, 1);

    // The month before anything's read: its dates alone.
    private CalendarDay[] Empty() => Cells([], [], []);

    private CalendarDay[] Cells(IReadOnlyList<ScheduleDay> schedule, IReadOnlyList<AttendanceSummary> attendance, IReadOnlyList<HolidayDetail> holidays)
    {
        var shapes = schedule.ToDictionary(d => d.Date, d => d.Shape);
        var worked = attendance.ToLookup(s => s.ShiftDate);
        var names = holidays.ToDictionary(h => h.Date, h => h.Name);
        var first = CalendarDay.FirstShown(Month);
        return
        [
            .. Enumerable.Range(0, CalendarDay.CellsShown).Select(first.AddDays).Select(date => new CalendarDay(
                date, date.Month == Month.Month, shapes.GetValueOrDefault(date), names.GetValueOrDefault(date), CalendarDay.MarkOf(worked[date]),
                worked[date].Any(s => s.ClockInIsManual || s.ClockOutIsManual))),
        ];
    }

    private void Ask()
    {
        RaisePropertyChanged(nameof(Heading));
        _asked.OnNext((Month, Shown?.Pin));
    }

    private async Task ReadMonthAsync((DateOnly Month, int? Pin) asked, CancellationToken cancellationToken)
    {
        var first = CalendarDay.FirstShown(asked.Month);
        var last = first.AddDays(CalendarDay.CellsShown - 1);
        var holidays = _services.Holidays.ListAsync(cancellationToken);
        var schedule = asked.Pin is { } pin
            ? _services.Schedule.ListAsync(new(first, last, [pin]), cancellationToken)
            : Task.FromResult<IReadOnlyList<ScheduleDay>>([]);

        // Up to today: a day to come has no punches yet, and isn't absent for it.
        var worked = asked.Pin is { } whose && first <= Today && _user.CanView(AccessArea.Attendance)
            ? _services.Attendance.GetAsync(new(first, last < Today ? last : Today, [whose]), cancellationToken)
            : Task.FromResult(new AttendanceRunResult([], [], [], []));
        await Task.WhenAll(holidays, schedule, worked);
        cancellationToken.ThrowIfCancellationRequested();
        _holidays = await holidays;
        Days = Cells(await schedule, (await worked).Summaries, _holidays);
        RaiseSelection();
    }

    private void RaiseSelection()
    {
        RaisePropertyChanged(nameof(SelectedDates));
        SetCommand.Refresh();
    }

    private async Task OpenApplyAsync(ScheduleType? type)
    {
        var (attendance, payroll) = (_services.Settings.GetAttendanceAsync(CancellationToken.None), _services.Settings.GetPayrollAsync(CancellationToken.None));
        await Task.WhenAll(attendance, payroll);
        var shapes = Shown is null ? [] : Days.Where(d => _selected.Contains(d.Date)).Select(d => d.Shape).ToList();
        var given = shapes.OfType<DayShape>().ToList();
        var isAlike = given.Count == shapes.Count && given.Select(DayText.KeyOf).Distinct().Count() == 1;
        Applying = new(new(Staff.Chosen, SelectedDates, isAlike ? given[0] : null, given.Count > 0 && !isAlike), type, await attendance, await payroll);
    }

    private async Task ApplyAsync()
    {
        if (Applying is { } form)
        {
            await SaveAsync(form.Accept(), [.. form.Employees.Select(e => e.Pin)], form.Dates);
            Applying = null;
        }
    }

    private Task SaveAsync(DayShape shape) => SaveAsync(shape, [.. Staff.Chosen.Select(e => e.Pin)], SelectedDates);

    private async Task SaveAsync(DayShape shape, IReadOnlyList<int> pins, IReadOnlyList<DateOnly> dates)
    {
        await _services.Editor.ApplyAsync(new(pins, dates, shape), CancellationToken.None);
        Ask();
        SuccessMessage = $"{shape.ScheduleType.ToText()} set for {Count(dates.Count, "day")}{(pins.Count > 1 ? $" of {pins.Count} employees" : null)}.";
    }

    private Task ClearAsync()
    {
        IReadOnlyList<int> pins = [.. Staff.Chosen.Select(e => e.Pin)];
        var dates = SelectedDates;
        var whose = pins.Count > 1 ? $" of {pins.Count} employees" : null;
        return RunWithConfirmationAsync($"Remove the schedule for {Count(dates.Count, "selected day")}{whose}?", async () =>
        {
            await _services.Editor.ClearAsync(new(pins, dates), CancellationToken.None);
            Ask();
            SuccessMessage = $"Schedule removed for {Count(dates.Count, "day")}{whose}.";
        });
    }

    private async Task MarkHolidayAsync(HolidayKind kind)
    {
        var date = SelectedDates[0];
        if (await AskName.Handle(new($"Mark as {kind.ToText()}", "Name", "Holiday", $"For everyone. {kind.ToNote()}")) is { } name)
        {
            await _services.Holidays.SaveAsync(new(0, date, name, kind), CancellationToken.None);
            Ask();
            SuccessMessage = $"{name.Trim()} added.";
        }
    }

    private Task RemoveHolidaysAsync()
    {
        var holidays = SelectedHolidays;
        return RunWithConfirmationAsync(
            $"Remove {string.Join(", ", holidays.Select(h => h.Name))}? Everyone's pay for the day changes.",
            async () =>
            {
                foreach (var holiday in holidays)
                {
                    await _services.Holidays.DeleteAsync(holiday.Id, CancellationToken.None);
                }

                Ask();
                SuccessMessage = holidays.Count == 1 ? "Holiday removed." : $"{holidays.Count} holidays removed.";
            });
    }

    private async Task AddEntryAsync()
    {
        var (employee, date) = (Shown!, OneDay!.Date);
        if (await _entry.AskAsync(new(0, employee.Pin, employee.DisplayName, date, null, PunchTypeLabel.ClockIn, null)) is not null)
        {
            Ask();
            SuccessMessage = "Manual entry added.";
        }
    }

    private async Task ImportAsync()
    {
        if (await ChooseWorkbook.Handle("Schedule") is not { } rows)
        {
            return;
        }

        if (rows.Count == 0)
        {
            throw new BusinessRuleException("That workbook has no schedule.");
        }

        var days = await _services.Editor.ImportAsync(new(rows), CancellationToken.None);
        await Staff.LoadAsync(CancellationToken.None);
        Ask();
        SuccessMessage = $"{Count(days, "day")} brought in, of {Count(rows.Count, "employee")}.";
    }

    private async Task ExportAsync()
    {
        var (from, to) = (Month, Month.AddMonths(1).AddDays(-1));
        var schedule = _services.Schedule.ListAsync(new(from, to, Staff.ChosenPins), CancellationToken.None);
        var departments = _services.Employees.ListDepartmentsAsync(CancellationToken.None);
        await Task.WhenAll(schedule, departments);
        if ((await schedule).Count == 0)
        {
            throw new BusinessRuleException("Nothing is scheduled in this month.");
        }

        if (await SaveWorkbook.Handle(new(from, to, Staff.Employees, await departments, await schedule)) is { } path)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)}.";
        }
    }

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
