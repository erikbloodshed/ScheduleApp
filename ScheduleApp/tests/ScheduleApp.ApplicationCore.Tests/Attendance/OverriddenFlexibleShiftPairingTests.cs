using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class OverriddenFlexibleShiftPairingTests
{
    private static readonly DateOnly Date = new(2026, 8, 20);
    private static readonly AttendancePolicy DefaultPolicy = new(); // FlexibleMinimumBreakGap = 1.0mh

    private static Employee Employee(int pin = 1001) => new()
    {
        Pin = pin,
        LastName = "Cruz",
        FirstName = "Juan",
    };

    private static ScheduleEntry FlexibleSchedule(Employee employee, decimal? workTimeHours = 8.0m) => new()
    {
        EmployeeId = employee.Pin,
        Employee = employee,
        ScheduleType = ScheduleType.Flexible,
        Date = Date,
        WorkTimeHours = workTimeHours,
    };

    // Ids matter here in a way they don't for the default-pairing tests: a saved
    // slot refers to a punch by (PunchId, IsManualPunch), so every fixture punch
    // needs a distinct, stable id.
    private static AttendanceLog DevicePunch(int employeeId, int id, TimeOnly timeOfDay) => new()
    {
        Id = id,
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.File,
    };

    private static AttendanceLog ManualPunch(int employeeId, int id, TimeOnly timeOfDay) => new()
    {
        Id = id,
        EmployeeId = employeeId,
        Timestamp = Date.ToDateTime(timeOfDay),
        Source = AttendanceLogSource.Manual,
        Reason = "Forgot to badge out",
        EnteredBy = "Test Fixture",
    };

    private static DayPunchPairing Pairing(int employeePin, params (AttendanceLog Punch, int Segment, PairingRole Role)[] slots) => new()
    {
        EmployeeId = employeePin,
        Date = Date,
        EditedBy = "Test Fixture",
        EditedAt = DateTime.UtcNow,
        Slots = [.. slots.Select(s => new DayPunchPairingSlot
        {
            PunchId = s.Punch.Id,
            IsManualPunch = s.Punch.Source == AttendanceLogSource.Manual,
            SegmentIndex = s.Segment,
            Role = s.Role,
        })],
    };

    [Test]
    public void Hand_paired_punches_turn_a_partial_day_complete()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 5.0m);

        var first = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var stray = DevicePunch(employee.Pin, 2, new TimeOnly(12, 0));
        var last = DevicePunch(employee.Pin, 3, new TimeOnly(13, 0));
        List<AttendanceLog> punches = [first, stray, last];

        // Sanity: without an override this day really is Partial.
        var withoutOverride = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        withoutOverride.Summaries.Should().ContainSingle().Which.Status.Should().Be(PunchStatus.Partial);

        // 8:00 in, 13:00 out, both in segment 0; the 12:00 stray is deliberately
        // left out of the pairing entirely, so it auto-appends (see the
        // auto-append test below for what that means on its own).
        var pairing = Pairing(employee.Pin,
            (first, 0, PairingRole.In),
            (last, 0, PairingRole.Out),
            (stray, 1, PairingRole.In));

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // Segment 0 is whole (8:00 -> 13:00 = 5h); segment 1 holds only the stray,
        // so it stays unpaired and the day is still Partial -- but the 5h is now
        // credited, which it wasn't before.
        summary.WorkedHours.Should().BeApproximately(5.0m, 0.0005m);
        summary.Status.Should().Be(PunchStatus.Partial);
        result.ClaimedPunches.Count.Should().Be(2);
        result.UnclaimedPunches.Should().ContainSingle().Which.Should().BeSameAs(stray);
    }

    [Test]
    public void Every_segment_whole_makes_the_day_complete()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var morningIn = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var morningOut = DevicePunch(employee.Pin, 2, new TimeOnly(12, 0));
        var afternoonIn = DevicePunch(employee.Pin, 3, new TimeOnly(13, 0));
        var afternoonOut = ManualPunch(employee.Pin, 1, new TimeOnly(17, 0)); // id 1 in the *manual* id space
        List<AttendanceLog> punches = [morningIn, morningOut, afternoonIn, afternoonOut];

        var pairing = Pairing(employee.Pin,
            (morningIn, 0, PairingRole.In),
            (morningOut, 0, PairingRole.Out),
            (afternoonIn, 1, PairingRole.In),
            (afternoonOut, 1, PairingRole.Out));

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Complete);
        summary.WorkedHours.Should().BeApproximately(8.0m, 0.0005m); // 4h + 4h
        result.ClaimedPunches.Count.Should().Be(4);
        result.UnclaimedPunches.Should().BeEmpty();

        // A device punch and a manual punch can share an id without colliding --
        // IsManualPunch is what tells the two id spaces apart.
        summary.ClockOut.Should().Be(new TimeOnly(17, 0));
        summary.ClockOutIsManual.Should().BeTrue();
    }

    [Test]
    public void Punch_arriving_after_the_save_is_auto_appended_by_time()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var morningIn = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var morningOut = DevicePunch(employee.Pin, 2, new TimeOnly(17, 0));

        var pairing = Pairing(employee.Pin,
            (morningIn, 0, PairingRole.In),
            (morningOut, 0, PairingRole.Out));

        // As saved: two punches, one whole segment, Complete.
        var before = AttendanceCalculator.CalculateShift(
            schedule, [morningIn, morningOut], DefaultPolicy, pairing);
        before.Summaries.Should().ContainSingle().Which.Status.Should().Be(PunchStatus.Complete);

        // A third punch turns up later, referenced by no slot.
        var lateArrival = DevicePunch(employee.Pin, 3, new TimeOnly(19, 0));
        var after = AttendanceCalculator.CalculateShift(
            schedule, [morningIn, morningOut, lateArrival], DefaultPolicy, pairing);
        var summary = after.Summaries.Should().ContainSingle().Which;

        // It lands after morningOut (an Out), so it takes the opposite role (In)
        // in that same segment -- leaving segment 0 as in/out/in, i.e. one whole
        // interval plus an orphan.
        summary.Status.Should().Be(PunchStatus.Partial);
        summary.WorkedHours.Should().BeApproximately(9.0m, 0.0005m); // the saved 8:00->17:00 still counts
        after.UnclaimedPunches.Should().ContainSingle().Which.Should().BeSameAs(lateArrival);
    }

    [Test]
    public void Slot_referencing_a_missing_punch_leaves_the_segment_half_open()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var morningIn = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var deletedSince = DevicePunch(employee.Pin, 99, new TimeOnly(17, 0));

        var pairing = Pairing(employee.Pin,
            (morningIn, 0, PairingRole.In),
            (deletedSince, 0, PairingRole.Out));

        // Punch 99 is not in the day's punch list any more.
        var result = AttendanceCalculator.CalculateShift(schedule, [morningIn], DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.Status.Should().Be(PunchStatus.Partial);
        summary.WorkedHours.Should().Be(0.0m);
        result.UnclaimedPunches.Should().ContainSingle().Which.Should().BeSameAs(morningIn);
    }

    [Test]
    public void Overridden_day_with_no_punches_left_is_absent()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee);
        var gone = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));

        var result = AttendanceCalculator.CalculateShift(
            schedule, [], DefaultPolicy, Pairing(employee.Pin, (gone, 0, PairingRole.In)));

        result.Summaries.Should().ContainSingle().Which.Status.Should().Be(PunchStatus.Absent);
    }

    [Test]
    public void Override_on_a_non_flexible_day_is_ignored()
    {
        var employee = Employee();
        var normal = new ScheduleEntry
        {
            EmployeeId = employee.Pin,
            Employee = employee,
            ScheduleType = ScheduleType.Normal,
            Date = Date,
            TimeIn = new TimeOnly(8, 0),
            WorkTimeHours = 8.0m,
        };

        var inPunch = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var outPunch = DevicePunch(employee.Pin, 2, new TimeOnly(17, 0));
        List<AttendanceLog> punches = [inPunch, outPunch];

        // A deliberately nonsensical pairing for this day -- both punches as Ins.
        var pairing = Pairing(employee.Pin,
            (inPunch, 0, PairingRole.In),
            (outPunch, 1, PairingRole.In));

        var withOverride = AttendanceCalculator.CalculateShift(normal, punches, DefaultPolicy, pairing);
        var withoutOverride = AttendanceCalculator.CalculateShift(normal, punches, DefaultPolicy);

        var a = withOverride.Summaries.Should().ContainSingle().Which;
        var b = withoutOverride.Summaries.Should().ContainSingle().Which;
        a.Status.Should().Be(b.Status);
        a.WorkedHours.Should().BeApproximately(b.WorkedHours, 0.0000005m);
        a.ClockIn.Should().Be(b.ClockIn);
        a.ClockOut.Should().Be(b.ClockOut);
    }

    [Test]
    public void Overridden_day_does_not_drop_a_duplicate_tap_the_default_path_would_normalize_away()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var firstTap = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var duplicateTap = DevicePunch(employee.Pin, 2, new TimeOnly(8, 8)); // 8 min later
        var badgeOut = DevicePunch(employee.Pin, 3, new TimeOnly(17, 43));
        List<AttendanceLog> punches = [firstTap, duplicateTap, badgeOut];

        // Default path: three punches, smallest adjacent gap is 8 min, so 8:08 is
        // normalized away and the day comes out Complete on 8:00 -> 17:43.
        var normalized = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var normalizedSummary = normalized.Summaries.Should().ContainSingle().Which;
        normalizedSummary.Status.Should().Be(PunchStatus.Complete);
        normalizedSummary.ClockIn.Should().Be(new TimeOnly(8, 0));

        // Hand-edited: the person says 8:08 is the real clock-in. That stands, and
        // 8:00 is left as the orphan rather than 8:08 being silently dropped.
        var pairing = Pairing(employee.Pin,
            (duplicateTap, 0, PairingRole.In),
            (badgeOut, 0, PairingRole.Out),
            (firstTap, 1, PairingRole.In));

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().BeApproximately(9.0m + 35.0m / 60.0m, 0.0005m); // 8:08 -> 17:43
        result.UnclaimedPunches.Should().ContainSingle().Which.Should().BeSameAs(firstTap);
    }

    [Test]
    public void Overlapping_rows_are_not_both_counted()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var morningIn = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var lunchOut = DevicePunch(employee.Pin, 2, new TimeOnly(12, 0));
        var lunchIn = DevicePunch(employee.Pin, 3, new TimeOnly(13, 0));
        var eveningOut = DevicePunch(employee.Pin, 4, new TimeOnly(17, 0));
        List<AttendanceLog> punches = [morningIn, lunchOut, lunchIn, eveningOut];

        var pairing = Pairing(employee.Pin,
            (morningIn, 0, PairingRole.In),
            (eveningOut, 0, PairingRole.Out),
            (lunchOut, 1, PairingRole.In),
            (lunchIn, 1, PairingRole.Out));

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().BeApproximately(9.0m, 0.0005m);
        summary.Status.Should().Be(PunchStatus.Partial);
        result.ClaimedPunches.Should().Equal([morningIn, eveningOut]);
        result.UnclaimedPunches.Should().Equal([lunchOut, lunchIn]);
    }

    [Test]
    public void Rows_that_meet_without_overlapping_both_count()
    {
        var employee = Employee();
        var schedule = FlexibleSchedule(employee, workTimeHours: 8.0m);

        var morningIn = DevicePunch(employee.Pin, 1, new TimeOnly(8, 0));
        var handover = DevicePunch(employee.Pin, 2, new TimeOnly(12, 0));
        var handoverAgain = ManualPunch(employee.Pin, 3, new TimeOnly(12, 0));
        var eveningOut = DevicePunch(employee.Pin, 4, new TimeOnly(16, 0));
        List<AttendanceLog> punches = [morningIn, handover, handoverAgain, eveningOut];

        var pairing = Pairing(employee.Pin,
            (morningIn, 0, PairingRole.In),
            (handover, 0, PairingRole.Out),
            (handoverAgain, 1, PairingRole.In),
            (eveningOut, 1, PairingRole.Out));

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy, pairing);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().BeApproximately(8.0m, 0.0005m);
        summary.Status.Should().Be(PunchStatus.Complete);
    }
}
