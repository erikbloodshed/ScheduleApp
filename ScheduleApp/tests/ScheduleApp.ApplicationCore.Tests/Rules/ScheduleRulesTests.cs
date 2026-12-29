using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Tests.Rules;

/// <summary>ScheduleRules: a day keeps the fields of its type alone, and what's wrong with one is refused.</summary>
public class ScheduleRulesTests
{
    private static FlexibleSegment Window(int start, int end) => new() { TimeIn = new(start, 0), TimeOut = new(end, 0) };

    private static ScheduleEntry Split(decimal hours, params FlexibleSegment[] windows) =>
        new() { ScheduleType = ScheduleType.SplitShift, WorkTimeHours = hours, FlexibleSegments = [.. windows] };

    [Test]
    public void A_field_of_another_type_is_dropped()
    {
        ScheduleEntry Filled(ScheduleType type) => new()
        {
            ScheduleType = type, WorkTimeHours = 8m, TimeIn = new(8, 0), IsPaidLeave = true, RestrictedTimeIn = new(5, 0), RestrictedTimeOut = new(21, 0),
            ClockInBufferBeforeHours = 1m, OvertimeEligibleOverride = true, FlexibleSegments = [Window(8, 17)],
        };

        var normal = ScheduleRules.Shape(Filled(ScheduleType.Normal));
        (normal.TimeIn, normal.ClockInBufferBeforeHours, normal.IsPaidLeave, normal.RestrictedTimeIn, normal.FlexibleSegments.Count).Should().Be((new TimeOnly(8, 0), 1m, null, null, 0));

        var flexible = ScheduleRules.Shape(Filled(ScheduleType.Flexible));
        (flexible.TimeIn, flexible.RestrictedTimeIn, flexible.ClockInBufferBeforeHours, flexible.FlexibleSegments.Count).Should().Be((null, new TimeOnly(5, 0), null, 0));

        var split = ScheduleRules.Shape(Filled(ScheduleType.SplitShift));
        (split.TimeIn, split.RestrictedTimeIn, split.FlexibleSegments.Count).Should().Be((null, null, 1));

        var leave = ScheduleRules.Shape(Filled(ScheduleType.Leave));
        (leave.WorkTimeHours, leave.OvertimeEligibleOverride, leave.IsPaidLeave).Should().Be((null, null, true));

        ScheduleRules.Shape(Filled(ScheduleType.OfficialBusiness)).OvertimeEligibleOverride.Should().BeNull();
    }

    [Test]
    public void A_rest_day_has_hours_only_when_its_worked_by_someone_paid_for_it()
    {
        var off = ScheduleRules.Shape(new() { ScheduleType = ScheduleType.RestDay });
        var worked = ScheduleRules.Shape(new() { ScheduleType = ScheduleType.RestDay, WorkTimeHours = 8m, TimeIn = new(8, 0) });
        (off.WorkTimeHours, worked.WorkTimeHours).Should().Be((null, 8m));

        Employee[] unpaid = [new() { LastName = "Cruz", FirstName = "Juan" }];
        ScheduleRules.EnsureMayWorkRestDay(off, unpaid);
        ScheduleRules.EnsureMayWorkRestDay(worked, [new() { QualifiesForRestDayPay = true }]);
        var working = () => ScheduleRules.EnsureMayWorkRestDay(worked, unpaid);
        working.Should().Throw<BusinessRuleException>().WithMessage("Cruz, Juan isn't paid for rest days worked*");
    }

    [Test]
    public void A_shift_needs_its_hours_and_its_time_in()
    {
        Refused(new() { TimeIn = new(8, 0) }).Should().Be("The work time in hours must be more than 0.");
        Refused(new() { TimeIn = new(8, 0), WorkTimeHours = 25m }).Should().Be("The work time in hours can be 24 at most.");
        Refused(new() { WorkTimeHours = 8m }).Should().Be("Give the shift a time in.");
        Refused(new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m, RestrictedTimeIn = new(5, 0) }).Should().Be("Give the punching window a time out.");
    }

    [Test]
    public void Windows_are_put_in_order_and_may_run_past_midnight()
    {
        var shape = ScheduleRules.Shape(Split(8m, Window(20, 2), Window(5, 9)));

        shape.FlexibleSegments.Select(s => s.TimeIn.Hour).Should().Equal(5, 20);
    }

    [Test]
    public void Windows_that_overlap_are_empty_or_too_short_are_refused()
    {
        Refused(Split(4m, Window(5, 10), Window(9, 13))).Should().StartWith("Punching windows can't overlap");
        Refused(Split(4m, Window(5, 5))).Should().Contain("can't be the same");
        Refused(Split(9m, Window(5, 9), Window(13, 17))).Should().StartWith("The punching windows are 8 hours in all, less than the 9 required");
    }

    [Test]
    public void A_shape_given_to_two_days_shares_no_windows()
    {
        var shape = ScheduleRules.Shape(Split(4m, Window(5, 9)));

        var (one, other) = (ScheduleRules.For(shape, 7, new(2026, 6, 15)), ScheduleRules.For(shape, 8, new(2026, 6, 15)));

        (one.EmployeeId, other.EmployeeId, one.FlexibleSegments.Count).Should().Be((7, 8, 1));
        one.FlexibleSegments.Single().Should().NotBeSameAs(other.FlexibleSegments.Single());
    }

    private static string Refused(ScheduleEntry day)
    {
        var shaping = () => ScheduleRules.Shape(day);
        return shaping.Should().Throw<BusinessRuleException>().Which.Message;
    }
}
