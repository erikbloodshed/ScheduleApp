using AwesomeAssertions;
using ScheduleApp.Presentation.Payroll;
using ScheduleApp.Presentation.Shared;

namespace ScheduleApp.Presentation.Tests.Shared;

/// <summary>PeriodPart: the half month showing, stepped through, or any two dates.</summary>
public class PeriodPartTests
{
    [Test]
    [Arguments("2026-02-01", "2026-02-15", "2026-02-16", "2026-02-28")]
    [Arguments("2026-12-16", "2026-12-31", "2027-01-01", "2027-01-15")]
    public async Task Next_is_the_half_month_after_and_Previous_goes_back(string from, string to, string nextFrom, string nextTo)
    {
        var period = new PeriodPart(TimeProvider.System);
        period.Set((Day(from), Day(to)));

        await period.NextCommand.ExecuteAsync();
        (period.From, period.To).Should().Be((Day(nextFrom), Day(nextTo)));

        await period.PreviousCommand.ExecuteAsync();
        (period.From, period.To).Should().Be((Day(from), Day(to)));
    }

    [Test]
    public void A_date_typed_past_the_other_takes_it_along_and_is_told_once()
    {
        var period = new PeriodPart(TimeProvider.System);
        period.Set((Day("2026-06-01"), Day("2026-06-15")));
        var changes = 0;
        period.Changed += () => changes++;

        period.SetFrom(Day("2026-06-20"));

        (period.From, period.To, changes).Should().Be((Day("2026-06-20"), Day("2026-06-20"), 1));
    }

    [Test]
    [Arguments("2026-12-01", "2026-12-15", "December 1-15, 2026")]
    [Arguments("2026-11-26", "2026-12-10", "Nov 26 - Dec 10, 2026")]
    [Arguments("2026-12-26", "2027-01-10", "Dec 26, 2026 - Jan 10, 2027")]
    public void A_payroll_is_named_after_its_period(string from, string to, string label) => PayrollRunState.LabelOf(Day(from), Day(to)).Should().Be(label);

    private static DateOnly Day(string date) => DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);
}
