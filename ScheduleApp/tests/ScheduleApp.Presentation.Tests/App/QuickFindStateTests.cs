using AwesomeAssertions;
using ScheduleApp.Presentation.App;

namespace ScheduleApp.Presentation.Tests.App;

/// <summary>Find (Ctrl+K): the screens and the employees by name, best first.</summary>
public class QuickFindStateTests
{
    private static readonly FoundRecord[] Records =
    [
        new("employees/1", "Dela Cruz, Juan", "Employee", "Production") { OtherName = "101" },
        new("employees/2", "Cruz, Ana", "Employee", "Packing") { OtherName = "102" },
        new("employees/3", "Peña, Mark", "Employee", "Packing") { OtherName = "103" },
        new("employees", "Employee List", "Screen", "Employees") { OtherName = "Employees" },
        new("payroll", "Payroll", "Screen", "Payroll"),
    ];

    [Test]
    public void Every_word_is_matched_ignoring_case_and_accents_with_the_closest_first()
    {
        Found(" cruz ").Should().Equal(["employees/2", "employees/1"], "starts with it, then a word starts with it");
        Found("juan cruz").Should().Equal("employees/1");
        Found("pena").Should().Equal("employees/3");
        Found("   ").Should().BeEmpty();
    }

    [Test]
    [Arguments("employee list")]
    [Arguments("Employees")]
    public void One_with_another_name_is_found_by_either(string query) => Found(query).Should().Equal("employees");

    [Test]
    public void An_employee_is_found_by_their_ID() => Found("103").Should().Equal("employees/3");

    private static IEnumerable<string> Found(string query) => QuickFindState.Match(Records, query).Select(r => r.Address);
}
