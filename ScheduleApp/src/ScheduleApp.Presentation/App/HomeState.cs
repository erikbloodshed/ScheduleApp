using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.PunchClocks;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.App;

/// <summary>
/// Home: the days of the last week whose punches need a second look (one with no pair, or none at all), and the punch clocks
/// heard from. Each is read only for whoever may see it.
/// </summary>
public sealed class HomeState : ScreenState
{
    /// <summary>How many days before today are looked at.</summary>
    public const int Days = 7;

    private readonly IAttendanceQueries _attendance;
    private readonly IPunchClocks _clocks;
    private readonly CurrentUserState _user;
    private readonly TimeProvider _clock;

    public HomeState(IAttendanceQueries attendance, IPunchClocks clocks, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        _attendance = attendance;
        _clocks = clocks;
        _user = user;
        _clock = clock;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    public ScreenCommand LoadCommand { get; }

    public bool CanSeeAttendance => _user.CanView(AccessArea.Attendance);

    public bool CanSeeClocks => _user.CanView(AccessArea.PunchClocks);

    /// <summary>The days with a punch missing, or all of them, latest first. Today isn't over, so it isn't among them.</summary>
    public TableRows<AttendanceSummary> ToCheck { get; } = [];

    public TableRows<ConnectedClock> Clocks { get; } = [];

    private async Task LoadAsync()
    {
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var attendance = CanSeeAttendance
            ? _attendance.GetAsync(new(today.AddDays(-Days), today.AddDays(-1)), CancellationToken.None)
            : Task.FromResult(new AttendanceRunResult([], [], [], []));
        var clocks = CanSeeClocks ? _clocks.GetStatusAsync(CancellationToken.None) : Task.FromResult(new PunchClockStatus(null, [], []));
        await Task.WhenAll(attendance, clocks);
        ToCheck.ReplaceWith(
            (await attendance).Summaries.Where(s => s.Status is PunchStatus.Partial or PunchStatus.Absent)
                .OrderByDescending(s => s.ShiftDate).ThenBy(s => s.EmployeeName, StringComparer.CurrentCultureIgnoreCase));
        Clocks.ReplaceWith((await clocks).Clocks);
    }
}
