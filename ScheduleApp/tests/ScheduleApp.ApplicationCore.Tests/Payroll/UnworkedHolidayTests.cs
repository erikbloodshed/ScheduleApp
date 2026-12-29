using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using static ScheduleApp.ApplicationCore.Tests.Payroll.PayrollCalculatorTestFixtures;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

/// <summary>Who's paid for a holiday they didn't work: Book III, Rule IV of the Labor Code's implementing rules, sections 2, 6 and 10.</summary>
public class UnworkedHolidayTests
{
    private static readonly DateOnly Start = new(2026, 4, 1);
    private static readonly DateOnly End = new(2026, 4, 15);
    private static readonly Holiday HolyThursday = new() { Date = new(2026, 4, 2), Name = "Maundy Thursday" };
    private static readonly Holiday GoodFriday = new() { Date = new(2026, 4, 3), Name = "Good Friday" };
    private static readonly Holiday BlackSaturday = new() { Date = new(2026, 4, 4), Name = "Black Saturday", Kind = HolidayKind.Special };
    private static readonly Holiday Kagitingan = new() { Date = new(2026, 4, 9), Name = "Araw ng Kagitingan" };

    private static readonly Employee ByTheDay = new() { Pin = 7, LastName = "Reyes", FirstName = "Ana", EmployeeType = EmployeeType.Daily, DailyRate = 800m };

    [Test]
    public void Present_the_workday_before_a_regular_holiday_is_paid_the_day() => PaidDays([Kagitingan], (9, MakeAbsent)).Should().Be(1);

    [Test]
    public void Absent_or_on_unpaid_leave_the_workday_before_is_not()
    {
        PaidDays([Kagitingan], (8, MakeAbsent), (9, MakeAbsent)).Should().Be(0);
        PaidDays([Kagitingan], (8, d => Leave(d, isPaid: false)), (9, MakeAbsent)).Should().Be(0);
    }

    [Test]
    public void Paid_leave_and_a_day_with_a_punch_missing_are_present_enough()
    {
        PaidDays([Kagitingan], (8, d => Leave(d, isPaid: true)), (9, MakeAbsent)).Should().Be(1);
        PaidDays([Kagitingan], (8, d => d.Status = PunchStatus.Partial), (9, MakeAbsent)).Should().Be(1);
    }

    [Test]
    public void A_rest_day_before_it_is_passed_over_for_the_workday_before_that()
    {
        PaidDays([Kagitingan], (8, d => MakeRestDay(d)), (9, MakeAbsent)).Should().Be(1);
        PaidDays([Kagitingan], (7, MakeAbsent), (8, d => MakeRestDay(d)), (9, MakeAbsent)).Should().Be(0);
    }

    [Test]
    public void Of_two_in_a_row_both_hang_on_the_day_before_the_first_and_working_the_first_earns_the_second()
    {
        Holiday[] holyWeek = [HolyThursday, GoodFriday];
        PaidDays(holyWeek, (2, MakeAbsent), (3, MakeAbsent)).Should().Be(2);
        PaidDays(holyWeek, (1, MakeAbsent), (2, MakeAbsent), (3, MakeAbsent)).Should().Be(0);

        // Thursday's premium and Friday's day.
        PaidDays(holyWeek, (1, MakeAbsent), (3, MakeAbsent)).Should().Be(2);
    }

    [Test]
    public void A_holiday_on_an_unworked_rest_day_or_a_day_with_no_schedule_is_paid_too()
    {
        PaidDays([Kagitingan], (9, d => MakeRestDay(d))).Should().Be(1);
        var unscheduled = BuildDays(ByTheDay.Pin, Start, End).Where(d => d.ShiftDate != Kagitingan.Date).ToList();
        PayrollCalculator.CalculateHolidayPay(ByTheDay, new(), unscheduled, Start, End, [Kagitingan]).Should().Be((800m, 1));
    }

    [Test]
    public void The_workday_before_may_be_in_the_period_before()
    {
        Holiday newYear = new() { Date = new(2026, 1, 1) };
        Holiday lastDay = new() { Date = new(2025, 12, 31), Kind = HolidayKind.Special };
        var (start, end) = (newYear.Date, new DateOnly(2026, 1, 15));
        var from = PayrollCalculator.AttendanceFrom(start, end, [lastDay, newYear]);
        from.Should().BeBefore(new(2025, 12, 30));

        decimal PayWith(Action<AttendanceSummary> thirtieth) => PayrollCalculator.CalculateHolidayPay(
            ByTheDay, new(), BuildDays(ByTheDay.Pin, from, end, (new(2025, 12, 30), thirtieth), (lastDay.Date, MakeAbsent), (newYear.Date, MakeAbsent)), start, end, [lastDay, newYear]).HolidayPayAmount;

        PayWith(_ => { }).Should().Be(800m, "the special day in between, not worked, is no workday");
        PayWith(MakeAbsent).Should().Be(0m);
    }

    [Test]
    public void Someone_who_has_not_started_yet_is_not_paid()
    {
        var days = BuildDays(ByTheDay.Pin, new(2026, 4, 13), End);

        PayrollCalculator.CalculateHolidayPay(ByTheDay, new(), days, Start, End, [Kagitingan]).Should().Be((0m, 0));
    }

    [Test]
    public void A_special_day_not_worked_is_no_work_no_pay_by_the_day() => PaidDays([BlackSaturday], (4, MakeAbsent)).Should().Be(0);

    [Test]
    public void By_the_month_a_special_day_not_worked_takes_nothing_off_the_salary()
    {
        var employee = MonthlyEmployee();
        employee.QualifiesForPremiumPay = true;

        decimal GrossWith(Action<AttendanceSummary> saturday)
        {
            var days = BuildDays(employee.Pin, Start, End, (BlackSaturday.Date, saturday));
            var lines = UsualLines.ChangesFor(employee, new(), days, [], Start, End, [BlackSaturday]);
            return PayrollCalculator.Calculate(employee, new(), days, lines, Start, End, holidays: [BlackSaturday]).TotalGrossPay;
        }

        GrossWith(MakeAbsent).Should().Be(15_000m);
        GrossWith(d => MakeRestDay(d)).Should().Be(15_000m, "a rest day takes nothing off, so there's nothing to put back");
    }

    [Test]
    public void Holidays_left_out_of_a_payslip_are_told()
    {
        var days = BuildDays(ByTheDay.Pin, Start, End);

        var result = PayrollCalculator.Calculate(ByTheDay, new(), days, [], Start, End, holidays: [Kagitingan]);

        (result.IsHolidayPayLeftOut, result.HolidayPayAmount).Should().Be((true, 800m), "Premium Pay isn't ticked for them");
        PayrollCalculator.Calculate(ByTheDay, new(), days, [], Start, End).IsHolidayPayLeftOut.Should().BeFalse();
    }

    private static int PaidDays(Holiday[] holidays, params (int DayOfApril, Action<AttendanceSummary> Configure)[] days)
    {
        var april = BuildDays(ByTheDay.Pin, Start, End, [.. days.Select(d => (new DateOnly(2026, 4, d.DayOfApril), d.Configure))]);
        var (pay, count) = PayrollCalculator.CalculateHolidayPay(ByTheDay, new(), april, Start, End, holidays);
        pay.Should().Be(800m * count);
        return count;
    }

    private static void Leave(AttendanceSummary day, bool isPaid) => (day.Status, day.IsPaidLeave) = (PunchStatus.Leave, isPaid);
}
