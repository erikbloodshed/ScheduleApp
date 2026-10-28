using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Enums;
using ScheduleApp.Core.Models;
using Xunit;

namespace ScheduleApp.Attendance.Tests;

/// <summary>
/// Covers the two things that need more than one day to go wrong: neighbouring
/// schedule entries taking each other's punches (PunchAllocator), and a Flexible
/// day that runs past midnight (FlexibleDayPunches.FindOvernightClose).
///
/// Each test allocates an employee's punches across their entries and then
/// calculates every entry from its own share -- the same two steps
/// AttendanceWorkflowService takes.
/// </summary>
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
        Assert.Single(results[date].Summaries);

    // ---- Scheduled shifts beside each other --------------------------------

    /// <summary>A 22:00-06:00 shift followed by an 08:00 one. The night shift's
    /// clock-out window runs to noon and the morning shift's clock-in window opens
    /// at 06:00, so each used to take the other's punch: the night shift clocked
    /// out at 7:55 (nearly two hours of overtime that never happened) and the
    /// morning shift clocked in at 6:02.</summary>
    [Fact]
    public void NightShiftThenMorningShift_EachKeepsItsOwnPunch()
    {
        var results = Run(
            [Normal(Day1, 22, 8m), Normal(Day2, 8, 9m)],
            [Punch(Day1, 22, 0), Punch(Day2, 6, 2), Punch(Day2, 7, 55), Punch(Day2, 17, 0)]);

        var night = Summary(results, Day1);
        Assert.Equal(PunchStatus.Complete, night.Status);
        Assert.Equal(new TimeOnly(6, 2), night.ClockOut);
        Assert.Equal(0.0, night.OvertimeHours);

        var morning = Summary(results, Day2);
        Assert.Equal(PunchStatus.Complete, morning.Status);
        Assert.Equal(new TimeOnly(7, 55), morning.ClockIn);
        Assert.Equal(new TimeOnly(17, 0), morning.ClockOut);

        // Nothing is left over on either side to be reported as orphaned.
        Assert.Empty(results[Day1].UnclaimedPunches);
        Assert.Empty(results[Day2].UnclaimedPunches);
    }

    /// <summary>The boundary sits inside the overlap and nowhere else, so an entry
    /// doesn't lose a stretch its neighbour was never going to look at: a day
    /// shift's late clock-out, hours before the next day's window opens, is still
    /// its own.</summary>
    [Fact]
    public void ShiftsThatDoNotReachEachOther_AreLeftAlone()
    {
        var punches = new List<AttendanceLog>
        {
            Punch(Day1, 8, 0), Punch(Day1, 21, 30), Punch(Day2, 8, 0), Punch(Day2, 17, 0),
        };
        List<ScheduleEntry> entries = [Normal(Day1, 8, 9m), Normal(Day2, 8, 9m)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);

        // Uncontested entries get the employee's own list back, not a copy.
        Assert.Same(punches, allocations[entries[0]].Punches);
        Assert.Same(punches, allocations[entries[1]].Punches);

        var results = Run(entries, punches);
        Assert.Equal(new TimeOnly(21, 30), Summary(results, Day1).ClockOut);
    }

    /// <summary>An entry that never looks at punches has nothing to contest, and
    /// doesn't get in the way of the two either side of it.</summary>
    [Fact]
    public void EntriesThatIgnorePunches_AreSkipped()
    {
        var leave = new ScheduleEntry
        {
            EmployeeId = Cruz.Pin, Employee = Cruz, ScheduleType = ScheduleType.Leave, Date = Day2,
        };
        var punches = new List<AttendanceLog> { Punch(Day1, 20, 0), Punch(Day2, 1, 0) };
        List<ScheduleEntry> entries = [Flexible(Day1), leave, Flexible(Day3)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);
        Assert.Same(punches, allocations[leave].Punches);

        var results = Run(entries, punches);
        Assert.Equal(PunchStatus.Complete, Summary(results, Day1).Status);
        Assert.Equal(5.0, Summary(results, Day1).WorkedHours, precision: 3);
    }

    // ---- A scheduled shift beside a Flexible day ---------------------------

    /// <summary>A Flexible day's window is the whole calendar day, which takes in
    /// the morning an overnight shift ends on. The shift's 6:02 clock-out used to
    /// be paired up as the Flexible day's first clock-in as well.</summary>
    [Fact]
    public void NightShiftThenFlexibleDay_TheClockOutIsNotAlsoAClockIn()
    {
        var results = Run(
            [Normal(Day1, 22, 8m), Flexible(Day2)],
            [Punch(Day1, 22, 0), Punch(Day2, 6, 2), Punch(Day2, 14, 0), Punch(Day2, 19, 0)]);

        var night = Summary(results, Day1);
        Assert.Equal(PunchStatus.Complete, night.Status);
        Assert.Equal(new TimeOnly(6, 2), night.ClockOut);

        var flexible = Summary(results, Day2);
        Assert.Equal(PunchStatus.Complete, flexible.Status);
        Assert.Equal(new TimeOnly(14, 0), flexible.ClockIn);
        Assert.Equal(5.0, flexible.WorkedHours, precision: 3);
    }

    // ---- A Flexible day that runs past midnight ----------------------------

    /// <summary>In at 8 PM, out at 1 AM, then an ordinary day. Used to be an
    /// unpaired 8 PM on the first day and, on the second, 1:00-9:00 credited as
    /// work with the 6 PM punch left over.</summary>
    [Fact]
    public void FlexibleDayPastMidnight_ClosesOnTheNextMorningsPunch()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0), Punch(Day2, 9, 0), Punch(Day2, 18, 0)]);

        var first = Summary(results, Day1);
        Assert.Equal(PunchStatus.Complete, first.Status);
        Assert.Equal(new TimeOnly(20, 0), first.ClockIn);
        Assert.Equal(new TimeOnly(1, 0), first.ClockOut);
        Assert.Equal(5.0, first.WorkedHours, precision: 3);

        var second = Summary(results, Day2);
        Assert.Equal(PunchStatus.Complete, second.Status);
        Assert.Equal(new TimeOnly(9, 0), second.ClockIn);
        Assert.Equal(9.0, second.WorkedHours, precision: 3);
    }

    /// <summary>Someone who works 8 PM to 1 AM every night. Each calendar day holds
    /// two punches -- last night's clock-out and tonight's clock-in -- which pair up
    /// perfectly well on their own as a nineteen-hour "shift", so nothing about the
    /// count gives it away.</summary>
    [Fact]
    public void HabitualOvernightWorker_EveryNightIsItsOwnDay()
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
            Assert.Equal(PunchStatus.Complete, summary.Status);
            Assert.Equal(new TimeOnly(20, 0), summary.ClockIn);
            Assert.Equal(new TimeOnly(1, 0), summary.ClockOut);
            Assert.Equal(5.0, summary.WorkedHours, precision: 3);
        }
    }

    /// <summary>The case the feature must not swallow: a forgotten clock-out,
    /// followed by the next morning's arrival eleven and a half hours later. That
    /// punch is nearer to the noon one after it than to last night's clock-in, so
    /// it's the start of its own day and the first day stays Partial.</summary>
    [Fact]
    public void ForgottenClockOut_DoesNotBorrowTheNextMorningsArrival()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 19, 0), Punch(Day2, 6, 30), Punch(Day2, 12, 0), Punch(Day2, 13, 0), Punch(Day2, 17, 0)]);

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);

        var second = Summary(results, Day2);
        Assert.Equal(PunchStatus.Complete, second.Status);
        Assert.Equal(new TimeOnly(6, 30), second.ClockIn);
        Assert.Equal(9.5, second.WorkedHours, precision: 3);
    }

    /// <summary>Past AttendancePolicy.FlexibleOvernightMaxHours the punch is too
    /// far away to be this day's clock-out, whatever follows it.</summary>
    [Fact]
    public void PunchBeyondTheOvernightReach_IsNotBorrowed()
    {
        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 8, 0), Punch(Day2, 2, 0)]);

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);
        Assert.Equal(PunchStatus.Partial, Summary(results, Day2).Status);
    }

    [Fact]
    public void ZeroOvernightReach_KeepsEveryFlexibleDayMidnightToMidnight()
    {
        var policy = new AttendancePolicy { FlexibleOvernightMaxHours = 0 };

        var results = Run(
            [Flexible(Day1), Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0)],
            policy);

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);
        Assert.Equal(PunchStatus.Partial, Summary(results, Day2).Status);
    }

    /// <summary>A RestrictedTimeOut already says exactly where the day ends, so
    /// nothing reaches past it.</summary>
    [Fact]
    public void RestrictedTimeOut_IsNeverReachedPast()
    {
        var restricted = Flexible(Day1);
        restricted.RestrictedTimeIn = new TimeOnly(6, 0);
        restricted.RestrictedTimeOut = new TimeOnly(23, 0);

        var results = Run(
            [restricted, Flexible(Day2)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0)]);

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);
        Assert.Equal(PunchStatus.Partial, Summary(results, Day2).Status);
    }

    /// <summary>The next day's scheduled window has a better claim than a Flexible
    /// day reaching for a clock-out: a 1 AM punch inside a 02:00 shift's clock-in
    /// window is that shift's clock-in.</summary>
    [Fact]
    public void PunchInsideTheNextDaysScheduledWindow_StaysThere()
    {
        var results = Run(
            [Flexible(Day1), Normal(Day2, 2, 8m)],
            [Punch(Day1, 20, 0), Punch(Day2, 1, 0), Punch(Day2, 10, 0)]);

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);

        var shift = Summary(results, Day2);
        Assert.Equal(PunchStatus.Complete, shift.Status);
        Assert.Equal(new TimeOnly(1, 0), shift.ClockIn);
    }

    /// <summary>A punch someone explicitly placed in the next day's saved pairing
    /// isn't handed to the day before.</summary>
    [Fact]
    public void PunchNamedByTheNextDaysSavedPairing_StaysThere()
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

        Assert.Equal(PunchStatus.Partial, Summary(results, Day1).Status);
        Assert.Equal([afterMidnight], results[Day2].ClaimedPunches);
    }

    /// <summary>The Day Punch Pairing editor greys punches by these windows, so
    /// they have to say what the calculation does: the first day reaches as far as
    /// its closing punch, and the second no longer starts at midnight.</summary>
    [Fact]
    public void EffectiveWindows_FollowTheAllocation()
    {
        var afterMidnight = Punch(Day2, 1, 0);
        List<AttendanceLog> punches = [Punch(Day1, 20, 0), afterMidnight, Punch(Day2, 9, 0), Punch(Day2, 18, 0)];
        List<ScheduleEntry> entries = [Flexible(Day1), Flexible(Day2)];

        var allocations = PunchAllocator.Allocate(entries, punches, DefaultPolicy);
        var firstDay = PunchAllocator.EffectiveWindows(entries[0], allocations[entries[0]], DefaultPolicy);
        var secondDay = PunchAllocator.EffectiveWindows(entries[1], allocations[entries[1]], DefaultPolicy);

        Assert.True(PunchCandidateWindows.IsCandidate(afterMidnight, firstDay));
        Assert.False(PunchCandidateWindows.IsCandidate(afterMidnight, secondDay));
        Assert.True(PunchCandidateWindows.IsCandidate(punches[2], secondDay));
        Assert.False(PunchCandidateWindows.IsCandidate(punches[2], firstDay));
    }
}
