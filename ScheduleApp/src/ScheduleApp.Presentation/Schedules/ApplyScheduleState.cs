using System.Globalization;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>A punching window of a split shift as it's typed.</summary>
public sealed class WindowRow : ObservableRow
{
    public TimeOnly? TimeIn { get; set => RaiseAndSetIfChanged(ref field, value); }

    public TimeOnly? TimeOut { get; set => RaiseAndSetIfChanged(ref field, value); }

    public decimal? ClockInBufferHours { get; set => RaiseAndSetIfChanged(ref field, value); }

    public decimal? ClockOutBufferHours { get; set => RaiseAndSetIfChanged(ref field, value); }
}

/// <summary>The days a schedule is set for.</summary>
/// <param name="Saved">What they have now, when they all have the same; null otherwise.</param>
/// <param name="IsMixed">Whether they have different ones, or only some have one.</param>
public sealed record ScheduleTarget(IReadOnlyList<EmployeeListItem> Employees, IReadOnlyList<DateOnly> Dates, DayShape? Saved, bool IsMixed);

/// <summary>
/// The form over the calendar that says what the days picked are to be: for one employee or all those ticked. A box left blank
/// takes the employee's own default, or the company's, which it shows greyed; a type's fields are the only ones it asks for
/// (ScheduleRules).
/// </summary>
public sealed class ApplyScheduleState : ObservableState
{
    /// <summary>What a new day starts at, and a punching window opens and closes at.</summary>
    public static readonly TimeOnly Opens = new(5, 0);

    /// <inheritdoc cref="Opens"/>
    public static readonly TimeOnly Closes = new(21, 0);

    private readonly AttendancePolicy _policy;
    private readonly PayrollPolicy _payroll;
    private bool _windowGiven;

    /// <param name="type">What they're to be; null for what they are, or Normal.</param>
    public ApplyScheduleState(
        ScheduleTarget target, ScheduleType? type, AttendancePolicy policy, PayrollPolicy payroll)
    {
        var (employees, dates, saved, isMixed) = target;
        (Employees, Dates, IsMixed, _policy, _payroll) = (employees, dates, isMixed, policy, payroll);
        IsEdit = saved is not null || isMixed;
        var day = saved ?? new DayShape
        {
            WorkTimeHours = Same(e => e.WorkTimeHours ?? policy.DefaultWorkTimeHours) ?? policy.DefaultWorkTimeHours,
            TimeIn = Opens,
            IsPaidLeave = employees is not [var one] || one.Defaults.LeaveIsPaid,
        };
        Day = day with
        {
            IsPaidLeave = day.IsPaidLeave ?? true,
            RestrictedTimeIn = day.RestrictedTimeIn ?? Opens,
            RestrictedTimeOut = day.RestrictedTimeOut ?? Closes,
        };
        foreach (var window in day.Windows)
        {
            Windows.Add(new()
            {
                TimeIn = window.TimeIn, TimeOut = window.TimeOut, ClockInBufferHours = window.ClockInBufferHours, ClockOutBufferHours = window.ClockOutBufferHours,
            });
        }

        _windowGiven = saved is not null;
        IsWorkedRestDay = MayWorkRestDay && saved is { ScheduleType: ScheduleType.RestDay, WorkTimeHours: not null };
        Type = type ?? day.ScheduleType;
        AddWindowCommand = ScreenCommand.Of(() => Windows.Add(new()));
    }

    public IReadOnlyList<EmployeeListItem> Employees { get; }

    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>Whether any of the days has a schedule already.</summary>
    public bool IsEdit { get; }

    /// <summary>Whether the days have different schedules, which the form can't show: what it saves takes the place of them all.</summary>
    public bool IsMixed { get; }

    public ScreenCommand AddWindowCommand { get; }

    /// <summary>What's typed, but for the type and a split shift's windows.</summary>
    public DayShape Day { get; set => RaiseAndSetIfChanged(ref field, value); }

    public TableRows<WindowRow> Windows { get; } = [];

    public ScheduleType Type
    {
        get;
        set
        {
            // The first look at a split shift has a window to start from.
            if (value == ScheduleType.SplitShift && !_windowGiven && Windows.Count == 0)
            {
                _windowGiven = true;
                Windows.Add(new() { TimeIn = Opens, TimeOut = Closes });
            }

            RaiseAndSetIfChanged(ref field, value);
        }
    }

    /// <summary>Whether a rest day is one to be worked, with hours of its own.</summary>
    public bool IsWorkedRestDay { get; set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>Whether all of them are paid for a rest day worked: one who isn't has no hours that day.</summary>
    public bool MayWorkRestDay => Employees.All(e => e.Defaults.QualifiesForRestDayPay);

    /// <summary>Whether the day has scheduled hours: all but leave, and a rest day off.</summary>
    public bool HasHours => Type != ScheduleType.Leave && (Type != ScheduleType.RestDay || IsWorkedRestDay);

    public bool HasTimeIn => HasHours && Type is not (ScheduleType.Flexible or ScheduleType.SplitShift);

    /// <summary>Whether it says itself how far about its times punches are looked for.</summary>
    public bool HasBuffers => HasTimeIn && Type != ScheduleType.OfficialBusiness;

    public bool HasPay => Type is not (ScheduleType.Leave or ScheduleType.OfficialBusiness);

    /// <summary>The names it's for, five at most.</summary>
    public string WhoText => Employees.Count <= 5
        ? string.Join("; ", Employees.Select(e => e.DisplayName))
        : $"{string.Join("; ", Employees.Take(5).Select(e => e.DisplayName))} and {Employees.Count - 5} more";

    /// <summary>The days as runs: "Dec 1 – 5, Dec 9 (6 days)".</summary>
    public string DaysText
    {
        get
        {
            List<(DateOnly From, DateOnly To)> runs = [];
            foreach (var date in Dates.Order())
            {
                if (runs is [.., var last] && last.To.AddDays(1) == date)
                {
                    runs[^1] = (last.From, date);
                }
                else
                {
                    runs.Add((date, date));
                }
            }

            return $"{string.Join(", ", runs.Select(Text))} ({(Dates.Count == 1 ? "1 day" : $"{Dates.Count} days")})";

            static string Text((DateOnly From, DateOnly To) run) =>
                run.From == run.To ? Short(run.From) : $"{Short(run.From)} – {(run.From.Month == run.To.Month ? run.To.Day.ToString(CultureInfo.CurrentCulture) : Short(run.To))}";

            static string Short(DateOnly date) => date.ToString("MMM d", CultureInfo.CurrentCulture);
        }
    }

    public string ClockInBeforeDefault => DefaultText(e => e.ClockInBufferBeforeHours ?? _policy.ClockInBufferBefore);

    public string ClockInAfterDefault => DefaultText(e => e.ClockInBufferAfterHours ?? _policy.ClockInBufferAfter);

    public string ClockOutBeforeDefault => DefaultText(e => e.ClockOutBufferBeforeHours ?? _policy.ClockOutBufferBefore);

    public string ClockOutAfterDefault => DefaultText(e => e.ClockOutBufferAfterHours ?? _policy.ClockOutBufferAfter);

    public string WindowInDefault => Text(_policy.FlexibleSegmentClockInBuffer);

    public string WindowOutDefault => Text(_policy.FlexibleSegmentClockOutBuffer);

    public string OvertimeRateDefault => Text(_payroll.OvertimeRatePercentage * 100);

    public string NightDiffRateDefault => Text(_payroll.NightDiffRatePercentage * 100);

    /// <summary>What each answer to a yes or no with a default is called: null first, for the employee's own.</summary>
    public string AnswerText(bool? answer, Func<EmployeeDefaults, bool> defaultOf, string yes, string no) => answer switch
    {
        true => yes,
        false => no,
        null => Same(e => defaultOf(e)) switch
        {
            { } same => $"Employee's default ({(same ? yes : no)})",
            null => "Employee's default (varies)",
        },
    };

    public void Remove(WindowRow window) => Windows.Remove(window);

    /// <summary>What's typed as a day, only the fields its type has; what isn't right for it is thrown.</summary>
    public DayShape Accept()
    {
        List<DayWindow> windows = [];
        if (Type == ScheduleType.SplitShift)
        {
            foreach (var row in Windows)
            {
                windows.Add(new(
                    row.TimeIn ?? throw new BusinessRuleException("Give each punching window a start."),
                    row.TimeOut ?? throw new BusinessRuleException("Give each punching window an end."),
                    row.ClockInBufferHours,
                    row.ClockOutBufferHours));
            }
        }

        // A rest day off keeps no hours typed while it was another type.
        return DayShape.Of(ScheduleRules.Shape((Day with
        {
            ScheduleType = Type,
            Windows = windows,
            WorkTimeHours = HasHours ? Day.WorkTimeHours : null,
            TimeIn = HasTimeIn ? Day.TimeIn : null,
        }).ToEntry()));
    }

    // What all of them have; null when they differ.
    private T? Same<T>(Func<EmployeeDefaults, T> of)
        where T : struct =>
        Employees.Select(e => of(e.Defaults)).Distinct().Take(2).ToList() is [var only] ? only : null;

    private string DefaultText(Func<EmployeeDefaults, decimal> of) => Same(of) is { } same ? Text(same) : "varies";

    private static string Text(decimal value) => value.ToString("0.####", CultureInfo.CurrentCulture);
}
