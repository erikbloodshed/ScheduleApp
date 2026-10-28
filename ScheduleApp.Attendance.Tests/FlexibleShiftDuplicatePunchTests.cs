using ScheduleApp.Core.Attendance;
using ScheduleApp.Core.Enums;
using ScheduleApp.Core.Models;
using Xunit;

namespace ScheduleApp.Attendance.Tests;

/// <summary>
/// Covers the duplicate handling that doesn't depend on the day's punch count
/// being odd (see FlexibleDayPunches.Normalize, passes 1 and 2), and
/// AttendancePolicy.DuplicatePunchMinutes being its own figure rather than
/// FlexibleMinimumBreakGap. FlexibleShiftOddPunchNormalizationTests covers the
/// odd-count pass that was already there.
///
/// Goes through the public AttendanceCalculator.CalculateShift entry point, same
/// convention as the other Flexible tests.
/// </summary>
public class FlexibleShiftDuplicatePunchTests
{
    private static readonly DateOnly Date = new(2026, 8, 20);
    private static readonly AttendancePolicy DefaultPolicy = new(); // DuplicatePunchMinutes = 5, FlexibleMinimumBreakGap = 1.0h

    private static readonly Employee Cruz = new() { Pin = 1001, LastName = "Cruz", FirstName = "Juan" };

    private static ScheduleEntry FlexibleSchedule() => new()
    {
        EmployeeId = Cruz.Pin,
        Employee = Cruz,
        ScheduleType = ScheduleType.Flexible,
        Date = Date,
        WorkTimeHours = 8.0m,
    };

    private static AttendanceLog DevicePunch(int hour, int minute) => new()
    {
        EmployeeId = Cruz.Pin,
        Timestamp = Date.ToDateTime(new TimeOnly(hour, minute)),
        Source = AttendanceLogSource.File,
    };

    private static AttendanceLog ManualPunch(int hour, int minute) => new()
    {
        EmployeeId = Cruz.Pin,
        Timestamp = Date.ToDateTime(new TimeOnly(hour, minute)),
        Source = AttendanceLogSource.Manual,
        Reason = "Forgot to badge",
        EnteredBy = "Test Fixture",
    };

    private static AttendanceSummary Calculate(List<AttendanceLog> punches, AttendancePolicy? policy = null) =>
        Assert.Single(AttendanceCalculator.CalculateShift(FlexibleSchedule(), punches, policy ?? DefaultPolicy).Summaries);

    /// <summary>A double tap at each end of the day is an even four punches, so the
    /// odd-count pass never looked at it -- and they paired off as two one-minute
    /// "shifts" with the real nine hours between them treated as the break:
    /// Complete, 0.03h worked.</summary>
    [Fact]
    public void DoubleTapAtBothEnds_IsOneInterval()
    {
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(17, 0), DevicePunch(17, 1)],
            DefaultPolicy);
        var summary = Assert.Single(result.Summaries);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Equal(new TimeOnly(8, 0), summary.ClockIn);
        Assert.Equal(new TimeOnly(17, 1), summary.ClockOut);
        Assert.Equal(9.0 + 1.0 / 60.0, summary.WorkedHours, precision: 3);

        // The two extra taps are reported back, not silently gone.
        Assert.Equal(2, result.ClaimedPunches.Count);
        Assert.Equal(2, result.UnclaimedPunches.Count);
    }

    /// <summary>A double tap on the way in plus a forgotten clock-out is also an
    /// even count. It used to read Complete with 1.02h worked (8:00-8:01 and
    /// 12:00-13:00 -- the lunch break); it's a Partial day with the morning
    /// credited.</summary>
    [Fact]
    public void DoubleTapPlusAMissedClockOut_IsPartialNotComplete()
    {
        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(12, 0), DevicePunch(13, 0)]);

        Assert.Equal(PunchStatus.Partial, summary.Status);
        Assert.Equal(4.0, summary.WorkedHours, precision: 3);
    }

    /// <summary>A run of taps collapses as a whole: each is measured against the
    /// one before it, not against the first.</summary>
    [Fact]
    public void TripleTap_CollapsesToOne()
    {
        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 3), DevicePunch(8, 6), DevicePunch(17, 0)]);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Equal(9.0, summary.WorkedHours, precision: 3);
    }

    /// <summary>Only the in-&gt;out direction is a duplicate. Out at 12:00 and back in
    /// at 12:02 is a (very) short break, which the merge pass folds into one
    /// interval exactly as it always has.</summary>
    [Fact]
    public void QuickOutAndBackIn_IsStillAShortBreakNotADuplicate()
    {
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(12, 0), DevicePunch(12, 2), DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = Assert.Single(result.Summaries);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Equal(9.0, summary.WorkedHours, precision: 3);
        Assert.Empty(result.UnclaimedPunches);
    }

    /// <summary>The case that made the shared one-hour figure untenable: the
    /// employee forgot to badge back in after lunch and the return was typed in at
    /// 12:45. Forty-five minutes from the 12:00 device punch was "a duplicate" by
    /// the break-gap measure, so the correction was thrown away and the day stayed
    /// Partial with 4h.</summary>
    [Fact]
    public void ManualPunchFillingAMissedLunchReturn_IsKept()
    {
        var manualReturn = ManualPunch(12, 45);
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(12, 0), manualReturn, DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = Assert.Single(result.Summaries);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Contains(manualReturn, result.ClaimedPunches);
        Assert.Empty(result.UnclaimedPunches);

        // 45 minutes is still under FlexibleMinimumBreakGap, so it isn't a break
        // either -- the two halves merge. That's the break policy, unchanged.
        Assert.Equal(9.0, summary.WorkedHours, precision: 3);
    }

    /// <summary>A hand-typed time is often a rounded guess, so it can sit further
    /// from the device punch it duplicates than DuplicatePunchMinutes. When that
    /// leaves the count odd, the odd-count pass still resolves it -- and gives way
    /// to the device punch rather than keeping the manual one because it happens to
    /// be the day's first.</summary>
    [Fact]
    public void ManualPunchBesideADevicePunchOnAnOddDay_GivesWayToTheDeviceOne()
    {
        var manualIn = ManualPunch(8, 0);
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [manualIn, DevicePunch(8, 12), DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = Assert.Single(result.Summaries);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Equal(new TimeOnly(8, 12), summary.ClockIn);
        Assert.False(summary.ClockInIsManual);
        Assert.Same(manualIn, Assert.Single(result.UnclaimedPunches));
    }

    /// <summary>0 turns the two count-independent passes off; what's left is the
    /// behaviour from before they existed.</summary>
    [Fact]
    public void ZeroDuplicateWindow_TurnsTheCountIndependentPassesOff()
    {
        var policy = new AttendancePolicy { DuplicatePunchMinutes = 0 };

        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(17, 0), DevicePunch(17, 1)], policy);

        Assert.Equal(PunchStatus.Complete, summary.Status);
        Assert.Equal(2.0 / 60.0, summary.WorkedHours, precision: 3);
    }
}
