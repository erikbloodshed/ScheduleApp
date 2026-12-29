using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using static ScheduleApp.ApplicationCore.Tests.Attendance.RestDayTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

public class RestDayNightDiffTests
{
    private static readonly TimeOnly ScheduledTimeIn = new(21, 0);
    private static readonly decimal ScheduledWorkTimeHours = 2m; // scheduled TimeOut = 11:00 PM

    private static List<AttendanceLog> NineToElevenPmPunches(int employeeId) =>
    [
        Punch(employeeId, new TimeOnly(21, 0)),
        Punch(employeeId, new TimeOnly(23, 0)),
    ];

    [Test]
    public void Eligible_employee_credits_the_overlapping_hour_as_night_diff()
    {
        var employee = Employee(qualifiesForNightDiff: true);
        var schedule = RestDaySchedule(employee, ScheduledTimeIn, ScheduledWorkTimeHours);
        var punches = NineToElevenPmPunches(employee.Pin);

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().Be(2.0m);
        summary.NightDiffHours.Should().Be(1.0m); // only the 10-11 PM portion
    }

    [Test]
    public void Ineligible_employee_reports_zero_night_diff_despite_the_same_overlap()
    {
        var employee = Employee(qualifiesForNightDiff: false);
        var schedule = RestDaySchedule(employee, ScheduledTimeIn, ScheduledWorkTimeHours);
        var punches = NineToElevenPmPunches(employee.Pin);

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        // WorkedHours is unaffected by night-diff eligibility -- only NightDiffHours
        // is suppressed.
        summary.WorkedHours.Should().Be(2.0m);
        summary.NightDiffHours.Should().Be(0.0m);
    }

    [Test]
    public void Per_day_override_takes_priority_over_the_employees_own_default()
    {
        // Employee defaults to eligible, but this specific Rest Day entry
        // overrides it off -- NightDifferentialCalculator.ResolveEligible
        // checks schedule.NightDiffEligibleOverride before falling back to
        // Employee.QualifiesForNightDiff.
        var employee = Employee(qualifiesForNightDiff: true);
        var schedule = RestDaySchedule(
            employee, ScheduledTimeIn, ScheduledWorkTimeHours, nightDiffEligibleOverride: false);
        var punches = NineToElevenPmPunches(employee.Pin);

        var result = AttendanceCalculator.CalculateShift(schedule, punches, DefaultPolicy);
        var summary = result.Summaries.Should().ContainSingle().Which;

        summary.WorkedHours.Should().Be(2.0m);
        summary.NightDiffHours.Should().Be(0.0m);
    }
}
