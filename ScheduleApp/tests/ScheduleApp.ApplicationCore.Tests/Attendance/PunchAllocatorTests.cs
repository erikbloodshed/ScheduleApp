using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class PunchAllocatorTests
{
    private static readonly DateOnly Day1 = new(2026, 8, 20);
    private static readonly DateOnly Day2 = Day1.AddDays(1);
    private static readonly DateOnly Day3 = Day1.AddDays(2);
    private static readonly DateOnly Day4 = Day1.AddDays(3);
    private static readonly AttendancePolicy DefaultPolicy = new(); // clock-in +/-2h, clock-out +/-6h, overnight reach 12h

    private static readonly Employee Cruz = new() { Pin = 1001, LastName = "Cruz", FirstName = "Juan" };

    private int _nextPunchId = 1;

    private static ScheduleEntry Flexible(DateOnly date) => new()
    {
        EmployeeId = Cruz.Pin,
        Employee = Cruz,
        ScheduleType = ScheduleType.Flexible,
        Date = date,
        WorkTimeHours = 8.0m,
    };

    private static ScheduleEntry Normal(DateOnly date, int startHour, decimal hours) => new()
    {
        EmployeeId = Cruz.Pin,
        Employee = Cruz,
        ScheduleType = ScheduleType.Normal,
        Date = date,
        TimeIn = new TimeOnly(startHour, 0),
        WorkTimeHours = hours,
    };

    private AttendanceLog Punch(DateOnly date, int hour, int minute) => new()
    {
        Id = _nextPunchId++,
        EmployeeId = Cruz.Pin,
        Timestamp = date.ToDateTime(new TimeOnly(hour, minute)),
        Source = AttendanceLogSource.File,
    };

    private static Dictionary<DateOnly, ShiftCalculationResult> Run(
        List<ScheduleEntry> entries,
        List<AttendanceLog> punches,
        AttendancePolicy? policy = null,
        Func<ScheduleEntry, DayPunchPairing?>? pairingFor = null)
    {
        policy ??= DefaultPolicy;
        var allocations = PunchAllocator.Allocate(entries, punches, policy, pairingFor);
        return entries.ToDictionary(
            entry => entry.Date,
            entry => AttendanceCalculator.CalculateShift(entry, allocations[entry].Punches, policy));
    }

    private static AttendanceSummary Summary(Dictionary<DateOnly, ShiftCalculationResult> results, DateOnly date) =>
        results[date].Summaries.Should().ContainSingle().Which;

    // ---- Scheduled shifts beside each other --------------------------------

    [Test]
    public void Night_shift_then_morning_shift_each_keeps_its_own_punch()
    {
        var results = Run(
            [Normal(Day1, 22, 8m), Normal(Day2, 8, 9m)],
            [Punch(Day1, 22, 0), Punch(Day2, 6, 2), Punch(Day2, 7, 55), Punch(Day2, 17, 0)]);

        var night = Summary(results, Day1);
        night.Status.Should().Be(PunchStatus.Complete);
        night.ClockOut.Should().Be(new TimeOnly(6, 2));
        night.OvertimeHours.Should().Be(0.0m);

        var morning = Summary(results, Day2);
        morning.Status.Should().Be(PunchStatus.Complete);
        morning.ClockIn.Should().Be(new TimeOnly(7, 55));
        morning.ClockOut.Should().Be(new TimeOnly(17, 0));

        // Nothing is left over on either side to be reported as orphaned.
        results[Day1].UnclaimedPunches.Should().BeEmpty();
        results[Day2].UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Shifts_that_do_not_reach_each_other_are_left_alone()
    {
        var punches = new List<AttendanceLog>
        {
            Punch(Day1, 8, 0), Punch(Day1, 21, 30), Punch(Day2, 8, 0), Punch(Day2, 17, 0),
        };
        List<ScheduleEntry> entries = [Normal(Day1, 8, 9m), Normal(Day2, 8, 9m)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);

        // Uncontested entries get the employee's own list back, not a copy.
        allocations[entries[0]].Punches.Should().BeSameAs(punches);
        allocations[entries[1]].Punches.Should().BeSameAs(punches);

        var results = Run(entries, punches);
        Summary(results, Day1).ClockOut.Should().Be(new TimeOnly(21, 30));
    }

    [Test]
    public void Entries_that_ignore_punches_are_skipped()
    {
        var leave = new ScheduleEntry
        {
            EmployeeId = Cruz.Pin, Employee = Cruz, ScheduleType = ScheduleType.Leave, Date = Day2,
        };
        var punches = new List<AttendanceLog> { Punch(Day1, 20, 0), Punch(Day2, 1, 0) };
        List<ScheduleEntry> entries = [Flexible(Day1), leave, Flexible(Day3)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);
        allocations[leave].Punches.Should().BeSameAs(punches);

        var results = Run(entries, punches);
        Summary(results, Day1).Status.Should().Be(PunchStatus.Complete);
        Summary(results, Day1).WorkedHours.Should().BeApproximately(5.0m, 0.0005m);
    }

    // ---- A scheduled shift beside a Flexible day ---------------------------

    [Test]
    public void Night_shift_then_flexible_day_the_clock_out_is_not_also_a_clock_in()
    {
        var results = Run(
            [Normal(Day1, 22, 8m), Flexible(Day2)],
            [Punch(Day1, 22, 0), Punch(Day2, 6, 2), Punch(Day2, 14, 0), Punch(Day2, 19, 0)]);

        var night = Summary(results, Day1);
        night.Status.Should().Be(PunchStatus.Complete);
        night.ClockOut.Should().Be(new TimeOnly(6, 2));

        var flexible = Summary(results, Day2);
        flexible.Status.Should().Be(PunchStatus.Complete);
        flexible.ClockIn.Should().Be(new TimeOnly(14, 0));
        flexible.WorkedHours.Should().BeApproximately(5.0m, 0.0005m);
    }

    // ---- A Flexible day that runs past midnight ----------------------------

    [Test]
    public void Flexible_day_past_midnight_closes_on_the_next_mornings_punch()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0), Punch(Day2, 9, 0), Punch(Day2, 18, 0)]);

        var first = Summary(results, Day1);
        first.Status.Should().Be(PunchStatus.Complete);
        first.ClockIn.Should().Be(new TimeOnly(20, 0));
        first.ClockOut.Should().Be(new TimeOnly(1, 0));
        first.WorkedHours.Should().BeApproximately(5.0m, 0.0005m);

        var second = Summary(results, Day2);
        second.Status.Should().Be(PunchStatus.Complete);
        second.ClockIn.Should().Be(new TimeOnly(9, 0));
        second.WorkedHours.Should().BeApproximately(9.0m, 0.0005m);
    }

    [Test]
    public void Habitual_overnight_worker_every_night_is_its_own_day()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2), Flexible(Day3)],
            [
                Punch(Day1, 20, 0), Punch(Day2, 1, 0),
                Punch(Day2, 20, 0), Punch(Day3, 1, 0),
                Punch(Day3, 20, 0), Punch(Day4, 1, 0),
            ]);

        foreach (var day in new[] { Day1, Day2, Day3 })
        {
            var summary = Summary(results, day);
            summary.Status.Should().Be(PunchStatus.Complete);
            summary.ClockIn.Should().Be(new TimeOnly(20, 0));
            summary.ClockOut.Should().Be(new TimeOnly(1, 0));
            summary.WorkedHours.Should().BeApproximately(5.0m, 0.0005m);
        }
    }

    [Test]
    public void Forgotten_clock_out_does_not_borrow_the_next_mornings_arrival()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 19, 0), Punch(Day2, 6, 30), Punch(Day2, 12, 0), Punch(Day2, 13, 0), Punch(Day2, 17, 0)]);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);

        var second = Summary(results, Day2);
        second.Status.Should().Be(PunchStatus.Complete);
        second.ClockIn.Should().Be(new TimeOnly(6, 30));
        second.WorkedHours.Should().BeApproximately(9.5m, 0.0005m);
    }

    [Test]
    public void Punch_beyond_the_overnight_reach_is_not_borrowed()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 8, 0), Punch(Day2, 2, 0)]);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);
        Summary(results, Day2).Status.Should().Be(PunchStatus.Partial);
    }

    [Test]
    public void Zero_overnight_reach_keeps_every_flexible_day_midnight_to_midnight()
    {
        var policy = new AttendancePolicy { FlexibleOvernightMaxHours = 0 };

        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0)],
            policy);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);
        Summary(results, Day2).Status.Should().Be(PunchStatus.Partial);
    }

    [Test]
    public void Restricted_time_out_is_never_reached_past()
    {
        var restricted = Flexible(Day1);
        restricted.RestrictedTimeIn = new TimeOnly(6, 0);
        restricted.RestrictedTimeOut = new TimeOnly(23, 0);

        var results = Run(
            [restricted, Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0)]);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);
        Summary(results, Day2).Status.Should().Be(PunchStatus.Partial);
    }

    [Test]
    public void Punch_inside_the_next_days_scheduled_window_stays_there()
    {
        var results = Run(
            [Flexible(Day1), Normal(Day2, 2, 8m)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0), Punch(Day2, 10, 0)]);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);

        var shift = Summary(results, Day2);
        shift.Status.Should().Be(PunchStatus.Complete);
        shift.ClockIn.Should().Be(new TimeOnly(1, 0));
    }

    [Test]
    public void Punch_named_by_the_next_days_saved_pairing_stays_there()
    {
        var eveningIn = Punch(Day1, 20, 0);
        var afterMidnight = Punch(Day2, 1, 0);
        List<AttendanceLog> punches = [eveningIn, afterMidnight];
        List<ScheduleEntry> entries = [Flexible(Day1), Flexible(Day2)];

        var nextDayPairing = new DayPunchPairing
        {
            EmployeeId = Cruz.Pin,
            Date = Day2,
            EditedBy = "Test Fixture",
            Slots = [new DayPunchPairingSlot { PunchId = afterMidnight.Id, SegmentIndex = 0, Role = PairingRole.In }],
        };

        var results = Run(entries, punches, pairingFor: entry => entry.Date == Day2 ? nextDayPairing : null);

        Summary(results, Day1).Status.Should().Be(PunchStatus.Partial);
        results[Day2].ClaimedPunches.Should().Equal([afterMidnight]);
    }

    [Test]
    public void Effective_windows_follow_the_allocation()
    {
        var afterMidnight = Punch(Day2, 1, 0);
        List<AttendanceLog> punches = [Punch(Day1, 20, 0), afterMidnight, Punch(Day2, 9, 0), Punch(Day2, 18, 0)];
        List<ScheduleEntry> entries = [Flexible(Day1), Flexible(Day2)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);
        var firstDay = PunchAllocator.EffectiveWindows(entries[0], allocations[entries[0]], DefaultPolicy);
        var secondDay = PunchAllocator.EffectiveWindows(entries[1], allocations[entries[1]], DefaultPolicy);

        PunchCandidateWindows.IsCandidate(afterMidnight, firstDay).Should().BeTrue();
        PunchCandidateWindows.IsCandidate(afterMidnight, secondDay).Should().BeFalse();
        PunchCandidateWindows.IsCandidate(punches[2], secondDay).Should().BeTrue();
        PunchCandidateWindows.IsCandidate(punches[2], firstDay).Should().BeFalse();
    }
}
