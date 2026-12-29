using System.Reactive.Subjects;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Shared;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>Whose attendance and of which days: the same for each of the Attendance screens, so a move between them keeps it.</summary>
public sealed class AttendanceScope(IEmployeeQueries employees, TimeProvider clock)
{
    public StaffPicker Staff { get; } = new(employees);

    public PeriodPart Period { get; } = new(clock);

    public AttendanceRequest Request => new(Period.From, Period.To, Staff.ChosenPins);
}

/// <summary>A punch as the tables have it.</summary>
/// <param name="Employee">Whose; "(no such employee)" for an ID that's nobody's.</param>
public sealed record PunchRow(AttendanceLog Punch, string Employee, string Department)
{
    public string TypeText => PunchTypeLabel.ToText(Punch.PunchType);

    public string SourceText => Punch.Source switch
    {
        AttendanceLogSource.Adms => "Clock",
        AttendanceLogSource.Network => "Fetched",
        AttendanceLogSource.Manual => "Manual",
        _ => "File",
    };
}

/// <summary>
/// An Attendance screen: it reads for the staff chosen and the period (<see cref="AttendanceScope"/>), again whenever either
/// changes while it's on show.
/// </summary>
public abstract class AttendanceScreenState : ScreenState, IDisposable
{
    private readonly Subject<AttendanceRequest> _asked = new();
    private readonly AttendanceScope _scope;

    protected AttendanceScreenState(AttendanceScope scope, ILogger logger)
        : base(logger)
    {
        _scope = scope;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(async () =>
        {
            await Staff.LoadAsync(CancellationToken.None);
            Ask();
        }));
        LoadLatest(_asked, ReadAsync);
        Staff.ChoiceChanged += OnScopeChanged;
        Period.Changed += OnScopeChanged;
    }

    public ScreenCommand LoadCommand { get; }

    public StaffPicker Staff => _scope.Staff;

    public PeriodPart Period => _scope.Period;

    /// <summary>Whether its page is up: it reads nothing for a change made while another screen is.</summary>
    public bool IsOnShow { get; set; }

    protected AttendanceRequest Request => _scope.Request;

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            Staff.ChoiceChanged -= OnScopeChanged;
            Period.Changed -= OnScopeChanged;
            _asked.Dispose();
        }
    }

    protected abstract Task ReadAsync(AttendanceRequest request, CancellationToken cancellationToken);

    protected void Ask() => _asked.OnNext(Request);

    protected PunchRow RowOf(AttendanceLog punch) => Staff.Employees.FirstOrDefault(e => e.Pin == punch.EmployeeId) is { } employee
        ? new(punch, employee.DisplayName, Staff.DepartmentOf(employee))
        : new(punch, "(no such employee)", string.Empty);

    private void OnScopeChanged()
    {
        if (IsOnShow)
        {
            Ask();
        }
    }
}
