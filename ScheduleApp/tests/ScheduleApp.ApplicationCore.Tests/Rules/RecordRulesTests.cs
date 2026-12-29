using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Tests.Rules;

/// <summary>Employees, manual entries, periods and settings as they're kept: tidied, or refused with why.</summary>
public class RecordRulesTests
{
    [Test]
    public void An_employee_is_tidied_and_one_with_no_number_or_name_is_refused()
    {
        var employee = new Employee { Pin = 7, LastName = " Cruz ", FirstName = "Juan", DailyRate = 645.12345m };
        EmployeeRules.Normalize(employee);
        (employee.LastName, employee.DailyRate).Should().Be(("Cruz", 645.1235m));

        Refused(() => EmployeeRules.Normalize(new() { Pin = 0, LastName = "Cruz", FirstName = "Juan" })).Should().Contain("Employee ID");
        Refused(() => EmployeeRules.Normalize(new() { Pin = 7, FirstName = "Juan" })).Should().Be("Type the last name.");
        Refused(() => EmployeeRules.Normalize(new() { Pin = 7, LastName = "Cruz", FirstName = "Juan", DailyRate = -1m })).Should().Be("The daily rate can't be less than 0.");
    }

    [Test]
    public void A_manual_entry_with_no_reason_says_what_it_is()
    {
        var entry = new ManualAttendanceLog { Timestamp = new(2026, 6, 15, 8, 0, 0), PunchType = PunchTypeLabel.ClockOut, Reason = " ", EnteredBy = "Ana" };
        ManualEntryRules.Normalize(entry);
        entry.Reason.Should().Be(PunchTypeLabel.ToText(PunchTypeLabel.ClockOut));

        entry.PunchType = 4;
        Refused(() => ManualEntryRules.Normalize(entry)).Should().Be("A manual entry is a clock-in or a clock-out.");
    }

    [Test]
    public void A_period_runs_forwards_and_a_little_over_a_year_at_most()
    {
        var from = new DateOnly(2026, 1, 1);
        PeriodRules.EnsureValid(from, from);
        PeriodRules.EnsureValid(from, from.AddDays(PeriodRules.MaxDays - 1));

        Refused(() => PeriodRules.EnsureValid(from, from.AddDays(-1))).Should().Be("The period ends before it starts.");
        Refused(() => PeriodRules.EnsureValid(from, from.AddDays(PeriodRules.MaxDays))).Should().Be("A period is 400 days at most.");
    }

    [Test]
    public void Settings_out_of_range_are_refused()
    {
        SettingsRules.Normalize(new AttendancePolicy());
        SettingsRules.Normalize(new PayrollPolicy { CompanyName = "Tinapayan" });

        Refused(() => SettingsRules.Normalize(new AttendancePolicy { ClockInBufferBefore = 25m })).Should().EndWith("can be 24 at most.");
        Refused(() => SettingsRules.Normalize(new PayrollPolicy { CompanyName = "Tinapayan", NetPayRoundingMultiple = 0m })).Should().Be("The net pay rounding must be more than 0.");
        Refused(() => SettingsRules.Normalize(new PayrollPolicy())).Should().StartWith("Type the company's name");
        Refused(() => SettingsRules.Normalize(new PunchClockSettings { Port = 70_000 })).Should().Contain("65535");
    }

    [Test]
    [Arguments("Packing", "Packing")]
    [Arguments("Bread/Cakes: [A]", "Bread Cakes   A ")]
    [Arguments("A department with a name longer than Excel takes", "A department with a name longer")]
    public void A_departments_sheet_has_a_name_Excel_takes(string department, string sheet) => SheetNames.Of(department).Should().Be(sheet);

    private static string Refused(Action keeping) => keeping.Should().Throw<BusinessRuleException>().Which.Message;
}
