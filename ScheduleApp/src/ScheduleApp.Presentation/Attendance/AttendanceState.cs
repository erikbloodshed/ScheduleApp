using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Settings;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>What the attendance summary's workbook is made of.</summary>
public sealed record AttendanceSheet(DateOnly From, DateOnly To, IReadOnlyList<AttendanceSummary> Rows, AttendancePolicy Policy);

/// <summary>A punch no scheduled day used.</summary>
/// <param name="IsNearSchedule">Whether there was a day it could have been of: a second tap, or one a better punch won over.</param>
public sealed record UnmatchedPunch(PunchRow Row, bool IsNearSchedule);

/// <summary>
/// The attendance summary: a row for each scheduled day of the period, or each window of a split shift, and how many days came
/// to what; and, on a page of their own, the punches no day used.
/// </summary>
public sealed class AttendanceState : AttendanceScreenState
{
    private readonly IAttendanceQueries _queries;
    private readonly ISettingsEditor _settings;
    private readonly CurrentUserState _user;
    private AttendanceRunResult _result = new([], [], [], []);

    public AttendanceState(
        AttendanceScope scope, IAttendanceQueries queries, ISettingsEditor settings, PunchDayState punches, CurrentUserState user, ILogger logger)
        : base(scope, logger)
    {
        (_queries, _settings, Punches, _user) = (queries, settings, punches, user);
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(ExportAsync), () => Rows.Count > 0);
        punches.Saved += () =>
        {
            if (IsOnShow)
            {
                Ask();
            }
        };
    }

    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: where the workbook was saved; null when it wasn't.</summary>
    public Interaction<AttendanceSheet, string?> SaveWorkbook { get; } = new();

    public PunchDayState Punches { get; }

    public bool MayEdit => _user.CanEdit(AccessArea.Attendance);

    /// <summary>The days shown, a department at a time, then by name and date.</summary>
    public TableRows<AttendanceSummary> Rows { get; } = [];

    public TableRows<UnmatchedPunch> Unmatched { get; } = [];

    /// <summary>How many days came to each outcome: a split shift's day once.</summary>
    public IReadOnlyDictionary<PunchStatus, int> Counts { get; private set; } = new Dictionary<PunchStatus, int>();

    private PunchStatus? _status;

    /// <summary>The outcome whose days alone are shown; null for all.</summary>
    public PunchStatus? Status
    {
        get => _status;
        set
        {
            RaiseAndSetIfChanged(ref _status, value);
            Fill();
        }
    }

    public Task AddEntryAsync(AttendanceSummary day) => RunSafelyAsync(async () =>
    {
        if (await Punches.Entry.AskAsync(new(0, day.EmployeeId, day.EmployeeName, day.ShiftDate, null, PunchTypeLabel.ClockIn, null)) is not null)
        {
            Ask();
            SuccessMessage = "Manual entry added.";
        }
    });

    protected override async Task ReadAsync(AttendanceRequest request, CancellationToken cancellationToken)
    {
        var result = await _queries.GetAsync(request, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _result = result;
        Counts = AttendanceDayStatus.ByDay(result.Summaries).CountBy(s => s).ToDictionary();
        RaisePropertyChanged(nameof(Counts));
        Unmatched.ReplaceWith(
            result.OrphanedPunches.Select(p => new UnmatchedPunch(RowOf(p), true)).Concat(result.UnscheduledPunches.Select(p => new UnmatchedPunch(RowOf(p), false)))
                .OrderBy(p => p.Row.Employee, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Row.Punch.Timestamp));
        Fill();
    }

    private void Fill()
    {
        // The days whose outcome it is: every window of such a day, whatever each came to by itself.
        var days = _result.Summaries.GroupBy(s => (s.EmployeeId, s.ShiftDate))
            .Where(g => _status is null || AttendanceDayStatus.Resolve(g.Select(s => s.Status)) == _status);
        Rows.ReplaceWith(days.SelectMany(g => g)
            .OrderBy(s => s.Department, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.EmployeeName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.EmployeeId).ThenBy(s => s.ShiftDate).ThenBy(s => s.CheckIn));
    }

    private async Task ExportAsync()
    {
        var policy = await _settings.GetAttendanceAsync(CancellationToken.None);
        if (await SaveWorkbook.Handle(new(Period.From, Period.To, [.. Rows], policy)) is { } path)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)}.";
        }
    }
}
