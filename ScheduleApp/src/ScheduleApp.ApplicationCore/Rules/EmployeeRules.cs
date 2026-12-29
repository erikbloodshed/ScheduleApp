using ScheduleApp.Domain.Entities;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>An employee as they're kept: named, with an Employee ID, and no rate or default below 0.</summary>
public static class EmployeeRules
{
    /// <summary>Checks <paramref name="employee"/> and tidies them in place.</summary>
    public static void Normalize(Employee employee)
    {
        ArgumentNullException.ThrowIfNull(employee);
        EnsureValidPin(employee.Pin);
        employee.LastName = TextRules.Required(employee.LastName, Employee.NameMaxLength, "the last name");
        employee.FirstName = TextRules.Required(employee.FirstName, Employee.NameMaxLength, "the first name");
        employee.DailyRate = NumberRules.NotNegative(employee.DailyRate, "the daily rate");
        employee.MonthlyRate = NumberRules.NotNegative(employee.MonthlyRate, "the monthly rate");
        employee.RestDayWorkPremiumPercentage = NumberRules.NotNegative(employee.RestDayWorkPremiumPercentage, "the rest day premium");
        employee.HolidayPremiumPercentage = NumberRules.NotNegative(employee.HolidayPremiumPercentage, "the holiday premium");
        employee.DefaultWorkTimeHours = employee.DefaultWorkTimeHours is { } hours
            ? NumberRules.Positive(hours, "the default work time", NumberRules.HoursInADay)
            : null;
        employee.DefaultSss = NumberRules.NotNegative(employee.DefaultSss, "the SSS contribution");
        employee.DefaultPhilHealth = NumberRules.NotNegative(employee.DefaultPhilHealth, "the PhilHealth contribution");
        employee.DefaultPagIbig = NumberRules.NotNegative(employee.DefaultPagIbig, "the Pag-IBIG contribution");
        employee.DefaultPremiumPay = NumberRules.NotNegative(employee.DefaultPremiumPay, "the premium pay");
        employee.DefaultAllowance = NumberRules.NotNegative(employee.DefaultAllowance, "the allowance");
        employee.DefaultCashAdvance = NumberRules.NotNegative(employee.DefaultCashAdvance, "the cash advance");
        employee.ClockInBufferBeforeHours = Buffer(employee.ClockInBufferBeforeHours, "before the time in");
        employee.ClockInBufferAfterHours = Buffer(employee.ClockInBufferAfterHours, "after the time in");
        employee.ClockOutBufferBeforeHours = Buffer(employee.ClockOutBufferBeforeHours, "before the time out");
        employee.ClockOutBufferAfterHours = Buffer(employee.ClockOutBufferAfterHours, "after the time out");
    }

    public static void EnsureValidPin(int pin)
    {
        if (pin <= 0)
        {
            throw new BusinessRuleException("Give the Employee ID they're enrolled under on the punch clock, a number above 0.");
        }
    }

    public static string TakenText(int pin) => $"Employee ID {pin} is another employee's.";

    private static decimal? Buffer(decimal? hours, string where) =>
        NumberRules.NotNegative(hours, $"the hours to look for a punch {where}", NumberRules.HoursInADay);
}
