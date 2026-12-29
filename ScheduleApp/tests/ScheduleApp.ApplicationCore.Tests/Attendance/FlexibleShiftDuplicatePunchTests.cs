using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class FlexibleShiftDuplicatePunchTests
{
    private static readonly DateOnly Date = new(2026, 8, 20);
    private static readonly AttendancePolicy DefaultPolicy = new(); // DuplicatePunchMinutes = 5, FlexibleMinimumBreakGap = 1.0mh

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
        AttendanceCalculator.CalculateShift(FlexibleSchedule(), punches, policy ?? DefaultPolicy).Summaries.Should().ContainSingle().Which;

    [Test]
    public void Double_tap_at_both_ends_is_one_interval()
    {
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(17, 0), DevicePunch(17, 1)],
            DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 0));
        summary.ClockOut.Should().Be(new TimeOnly(17, 1));
        summary.WorkedHours.Should().BeApproximately(9.0m + 1.0m / 60.0m, 0.0005m);

        // The two extra taps are reported back, not silently gone.
        result.ClaimedPunches.Count.Should().Be(2);
        result.UnclaimedPunches.Count.Should().Be(2);
    }

    [Test]
    public void Double_tap_plus_a_missed_clock_out_is_partial_not_complete()
    {
        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(12, 0), DevicePunch(13, 0)]);

        summary.Status.Should().Be(PunchStatus.Partial);
        summary.WorkedHours.Should().BeApproximately(4.0m, 0.0005m);
    }

    [Test]
    public void Triple_tap_collapses_to_one()
    {
        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 3), DevicePunch(8, 6), DevicePunch(17, 0)]);

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().BeApproximately(9.0m, 0.0005m);
    }

    [Test]
    public void Quick_out_and_back_in_is_still_a_short_break_not_a_duplicate()
    {
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(12, 0), DevicePunch(12, 2), DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().BeApproximately(9.0m, 0.0005m);
        result.UnclaimedPunches.Should().BeEmpty();
    }

    [Test]
    public void Manual_punch_filling_a_missed_lunch_return_is_kept()
    {
        var manualReturn = ManualPunch(12, 45);
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [DevicePunch(8, 0), DevicePunch(12, 0), manualReturn, DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        result.ClaimedPunches.Should().Contain(manualReturn);
        result.UnclaimedPunches.Should().BeEmpty();

        // 45 minutes is still under FlexibleMinimumBreakGap, so it isn't a break
        // either -- the two halves merge. That's the break policy, unchanged.
        summary.WorkedHours.Should().BeApproximately(9.0m, 0.0005m);
    }

    [Test]
    public void Manual_punch_beside_a_device_punch_on_an_odd_day_gives_way_to_the_device_one()
    {
        var manualIn = ManualPunch(8, 0);
        var result = AttendanceCalculator.CalculateShift(
            FlexibleSchedule(),
            [manualIn, DevicePunch(8, 12), DevicePunch(17, 0)],
            DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.ClockIn.Should().Be(new TimeOnly(8, 12));
        summary.ClockInIsManual.Should().BeFalse();
        result.UnclaimedPunches.Should().ContainSingle().Which.Should().BeSameAs(manualIn);
    }

    [Test]
    public void Zero_duplicate_window_turns_the_count_independent_passes_off()
    {
        var policy = new AttendancePolicy { DuplicatePunchMinutes = 0 };

        var summary = Calculate([DevicePunch(8, 0), DevicePunch(8, 1), DevicePunch(17, 0), DevicePunch(17, 1)], policy);

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().BeApproximately(2.0m / 60.0m, 0.0005m);
    }
}
