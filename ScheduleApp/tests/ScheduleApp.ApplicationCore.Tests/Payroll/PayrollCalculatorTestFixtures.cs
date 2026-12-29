using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Tests.Payroll;

internal static class PayrollCalculatorTestFixtures
{
    public static List<AttendanceSummary> BuildDays(
        int employeeId,
        DateOnly start,
        DateOnly end,
        params (DateOnly Date, Action<AttendanceSummary> Configure)[] overrides)
    {
        var overrideMap = overrides.ToDictionary(o => o.Date, o => o.Configure);
        var result = new List<AttendanceSummary>();

        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var summary = new AttendanceSummary
            {
                EmployeeId = employeeId,
                ShiftDate = date,
                Status = PunchStatus.Complete,
                ScheduleType = ScheduleType.Normal,
            };

            if (overrideMap.TryGetValue(date, out var configure))
            {
                configure(summary);
            }

            result.Add(summary);
        }

        return result;
    }

    public static void MakeRestDay(AttendanceSummary summary, decimal workedHours = 0)
    {
        summary.ScheduleType = ScheduleType.RestDay;
        summary.Status = PunchStatus.RestDay;
        summary.WorkedHours = workedHours;
    }

    public static void MakeAbsent(AttendanceSummary summary)
    {
        summary.Status = PunchStatus.Absent;
    }

    public static Employee MonthlyEmployee(
        int pin = 1001,
        decimal monthlyRate = 30_000.00m,
        decimal? restDayWorkPremiumPercentage = null) => new()
    {
        Pin = pin,
        LastName = "Cruz",
        FirstName = "Juan",
        EmployeeType = EmployeeType.Monthly,
        MonthlyRate = monthlyRate,
        RestDayWorkPremiumPercentage = restDayWorkPremiumPercentage,
        QualifiesForRestDayPay = true,
    };
}
