using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Payroll;

namespace ScheduleApp.Presentation.Tests.Payroll;

/// <summary>Payslips on Letter pages: four to a page, and one too long for a quarter on a page of its own.</summary>
public class PayslipPagesTests
{
    [Test]
    public void Six_short_ones_take_two_pages_and_a_long_one_another()
    {
        var pages = PayslipPages.Of([Slip(1, 0), Slip(2, 1), Slip(3, 40), Slip(4, 0), Slip(5, 0), Slip(6, 0), Slip(7, 0)]);

        pages.Select(p => (string.Join(",", p.Slips.Select(s => s.EmployeeId)), p.IsWhole)).Should().Equal(("1,2,4,5", false), ("6,7", false), ("3", true));
    }

    private static PayrollResult Slip(int pin, int incentives) => new()
    {
        EmployeeId = pin,
        EmployeeName = "Cruz, Juan",
        PeriodStart = new(2026, 6, 1),
        PeriodEnd = new(2026, 6, 15),
        ComputedGrossPay = [new("Basic Pay (1D)", 800m)],
        ComputedDeductions = [],
        DeductionAdjustmentGroups = [],
        WorkDays = 1,
        UndertimeHours = 0m,
        UndertimePayAmount = 0m,
        UndertimeWaived = false,
        OvertimeHours = 0m,
        NightDiffHours = 0m,
        RestDayHours = 0m,
        RestDayPayAmount = 0m,
        HolidayWorkedDays = 0,
        HolidayPayAmount = 0m,
        UnscheduledDayCount = 0,
        NetPayRoundingMultiple = 0.01m,
        GrossPayAdjustmentGroups =
        [
            new(PayrollAdjustmentType.Incentive, [.. Enumerable.Range(0, incentives).Select(i => new PayrollAdjustment { Type = PayrollAdjustmentType.Incentive, Description = $"Extra {i}", Amount = 1m })]),
        ],
    };
}
