using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Tests.Attendance;

/// <summary>PunchReach: the day's dialog shows the whole date, and past midnight as far as the shift's punches may be.</summary>
public class PunchReachTests
{
    private static readonly DateOnly Monday = new(2026, 6, 15);

    private static PunchReach Of(ScheduleEntry day) => PunchReach.Of(day, [day], [], [], new());

    [Test]
    public void A_day_shift_shows_its_date()
    {
        var reach = Of(new() { EmployeeId = 7, Date = Monday, TimeIn = new(8, 0), WorkTimeHours = 9m });

        DateOnly.FromDateTime(reach.Shown.Start).Should().Be(Monday);
        DateOnly.FromDateTime(reach.Shown.End).Should().Be(Monday);
    }

    [Test]
    public void A_night_shift_shows_into_the_next_morning()
    {
        var reach = Of(new() { EmployeeId = 7, Date = Monday, TimeIn = new(20, 0), WorkTimeHours = 9m });

        reach.Shown.Start.Should().Be(Monday.ToDateTime(TimeOnly.MinValue));
        reach.Shown.End.Should().Be(Monday.AddDays(1).ToDateTime(new(11, 0)), "six hours past the 5:00 AM it ends at");
        reach.Windows.Should().NotBeEmpty();
    }
}
