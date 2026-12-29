using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

public class PayrollCalculatorDailyRatedRegressionTests
{
    private static readonly PayrollPolicy Policy = new(); // StandardHoursPerDay=8, OT=25%, ND=10%

    [Test]
    public void Daily_rated_employee_basic_pay_overtime_night_diff_and_rest_day_pay_all_compute_independently()
    {
        var employee = new Employee
        {
            Pin = 2002,
            LastName = "Santos",
            FirstName = "Maria",
            EmployeeType = EmployeeType.Daily,
            DailyRate = 800.00m,
            RestDayWorkPremiumPercentage = 0.20m,
            QualifiesForRestDayPay = true,
        };

        var start = new DateOnly(2026, 8, 1);
        var end = new DateOnly(2026, 8, 15);

        var restDaySunday1 = new DateOnly(2026, 8, 2);
        var restDaySunday2Worked = new DateOnly(2026, 8, 9);
        var absentDay = new DateOnly(2026, 8, 7);
        var overtimeDay = new DateOnly(2026, 8, 8);
        var nightDiffDay = new DateOnly(2026, 8, 10);

        List<AttendanceSummary> summaries = [];
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var summary = new AttendanceSummary
            {
                EmployeeId = employee.Pin,
                ShiftDate = date,
                Status = PunchStatus.Complete,
                ScheduleType = ScheduleType.Normal,
            };

            if (date == restDaySunday1)
            {
                summary.ScheduleType = ScheduleType.RestDay;
                summary.Status = PunchStatus.RestDay;
            }
            else if (date == restDaySunday2Worked)
            {
                summary.ScheduleType = ScheduleType.RestDay;
                summary.Status = PunchStatus.RestDay;
                summary.WorkedHours = 4; // worked, at the 20% Rest Day premium above
            }
            else if (date == absentDay)
            {
                summary.Status = PunchStatus.Absent;
            }
            else if (date == overtimeDay)
            {
                summary.OvertimeHours = 2;
            }
            else if (date == nightDiffDay)
            {
                summary.NightDiffHours = 1;
            }

            summaries.Add(summary);
        }

        var result = PayrollCalculator.Calculate(employee, Policy, summaries, [], start, end);

        // Basic Pay: flat DailyRate * credited days -- 15 total days minus
        // 2 RestDay minus 1 Absent = 12 Complete days -- untouched by any
        // EmployeeType/divisor logic.
        result.ComputedGrossPay[0].Amount.Should().Be(9600.00m); // 800 * 12
        result.ComputedGrossPay[0].Label.Should().Be("Basic Pay (12D)");
        result.WorkDays.Should().Be(12);

        // Overtime/Night Diff: hourlyRate = 800/8 = 100 -- same formula,
        // same figures as before this feature existed.
        result.OvertimeHours.Should().Be(2.00m);
        result.ComputedGrossPay[1].Amount.Should().Be(250.00m); // 100 * 2 * 1.25m
        result.NightDiffHours.Should().Be(1.00m);
        result.ComputedGrossPay[2].Amount.Should().Be(10.00m); // 100 * 1 * 0.10m

        // Rest Day Pay: the one new line, but applies identically to a
        // Daily-rated employee -- 100 * 4 * 1.20m = 480.00m -- and Aug 9 still
        // contributed nothing to (and cost nothing from) Basic Pay above.
        result.RestDayHours.Should().Be(4.00m);
        result.ComputedGrossPay[3].Amount.Should().Be(480.00m);

        result.ComputedDeductions[0].Amount.Should().Be(0.00m); // Undertime
        result.UnscheduledDayCount.Should().Be(0);
    }
}
