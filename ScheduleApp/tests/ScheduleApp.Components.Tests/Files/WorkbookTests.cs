using System.Globalization;
using AwesomeAssertions;
using Syncfusion.XlsIO;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Components.Files;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Components.Tests.Files;

/// <summary>The workbooks: what's exported reads back the same, and a row that can't be read is refused by its number.</summary>
public class WorkbookTests
{
    private static readonly DateOnly Monday = new(2026, 6, 15);

    private static EmployeeListItem Employee(int pin, string last, string first, int? department) =>
        new(pin, pin, last, first, department, false, new(true, true, true, false, true, null, null, null, null, null));

    [Test]
    public void A_schedule_exported_reads_back_day_for_day()
    {
        DayShape normal = new() { TimeIn = new(8, 0), WorkTimeHours = 8.5m, ClockInBufferBeforeHours = 1.5m };
        DayShape split = new()
        {
            ScheduleType = ScheduleType.SplitShift, WorkTimeHours = 8m,
            Windows = [new(new(5, 0), new(9, 0), 0.5m, 1m), new(new(13, 0), new(17, 0))],
        };
        DayShape flexible = new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m, RestrictedTimeIn = new(5, 0), RestrictedTimeOut = new(21, 0) };
        ScheduleDay[] days =
        [
            new(7, Monday, normal), new(7, Monday.AddDays(1), normal), new(7, Monday.AddDays(2), split), new(7, Monday.AddDays(3), split),
            new(7, Monday.AddDays(6), new() { ScheduleType = ScheduleType.RestDay }), new(8, Monday, flexible), new(8, Monday.AddDays(1), new() { ScheduleType = ScheduleType.Leave }),
        ];

        var file = ScheduleWorkbook.Build(new(Monday, Monday.AddDays(6), [Employee(7, "Dela Cruz", "Juan", 1), Employee(8, "Reyes, Jr.", "Ana", null)], [new(1, "Packing")], days));
        var read = ScheduleWorkbook.Read(new MemoryStream(file));

        read.Select(e => (e.Sheet, e.Pin, e.LastName, e.FirstName)).Should().Equal(("Packing", 7, "Dela Cruz", "Juan"), ("Unassigned", 8, "Reyes, Jr.", "Ana"));
        read.SelectMany(e => e.Days.Select(d => (e.Pin, d.Date, DayText.KeyOf(d.Shape)))).Should().Equal(days.Select(d => (d.Pin, d.Date, DayText.KeyOf(d.Shape))));
    }

    [Test]
    public void Employees_exported_read_back_the_same()
    {
        var juan = new EmployeeDetail
        {
            Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = 1, DailyRate = 645.25m, QualifiesForOvertime = true,
            QualifiesForNightDiff = false, DefaultSss = 500m, DefaultLeaveIsPaid = true,
        };

        var read = EmployeeWorkbook.Read(new MemoryStream(EmployeeWorkbook.Build(new([juan], [new(1, "Packing")]))));

        var row = read.Should().ContainSingle().Which;
        (row.Pin, row.LastName, row.FirstName, row.Department, row.DailyRate).Should().Be((7, "Cruz", "Juan", "Packing", (decimal?)645.25m));
        (row.QualifiesForOvertime, row.QualifiesForNightDiff, row.Sss, row.LeaveIsPaid).Should().Be(((bool?)true, (bool?)false, (decimal?)500m, (bool?)true));
    }

    [Test]
    public void Manual_entries_exported_read_back_the_same()
    {
        AttendanceLog[] entries =
        [
            new() { EmployeeId = 7, Timestamp = Monday.ToDateTime(new(8, 3)), PunchType = 0, Source = AttendanceLogSource.Manual, Reason = "Forgot", EnteredBy = "Ana" },
            new() { EmployeeId = 7, Timestamp = Monday.ToDateTime(new(17, 0)), PunchType = 1, Source = AttendanceLogSource.Manual, Reason = "Clock was down", EnteredBy = "Ana" },
        ];

        var read = ManualEntryWorkbook.Read(new MemoryStream(ManualEntryWorkbook.Build(entries)));

        read.Select(e => (e.Pin, e.Timestamp, e.PunchType, e.Reason)).Should().Equal(entries.Select(e => (e.EmployeeId, e.Timestamp, e.PunchType, e.Reason!)));
    }

    [Test]
    public void What_cant_be_read_is_told_by_its_row_all_at_once()
    {
        using var engine = new ExcelEngine();
        var workbook = engine.Excel.Workbooks.Create(["Employees"]);
        var sheet = workbook.Worksheets[0];
        sheet.ImportArray(new object[,] { { "EmployeeId", "LastName", "FirstName", "DailyRate" }, { "seven", "Cruz", "Juan", 645 }, { 8, "Reyes", "Ana", "a lot" } }, 1, 1);
        using var file = new MemoryStream();
        workbook.SaveAs(file);
        file.Position = 0;

        var reading = () => EmployeeWorkbook.Read(file);

        reading.Should().Throw<BusinessRuleException>().Which.Message.Should().Contain("Row 2").And.Contain("Row 3");
    }

    [Test]
    public void The_summarys_formulas_come_to_the_figures_the_app_has()
    {
        var employee = new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan", Department = new() { Name = "Packing" } };
        ScheduleEntry[] entries =
        [
            .. Enumerable.Range(0, 3).Select(i => new ScheduleEntry { EmployeeId = 7, Date = Monday.AddDays(i), TimeIn = new(8, 0), WorkTimeHours = 9m, Employee = employee }),
            new() { EmployeeId = 7, Date = Monday.AddDays(3), TimeIn = new(20, 0), WorkTimeHours = 9m, Employee = employee },
        ];
        AttendanceLog Punch(int day, int hour, int minute, int type) => new() { EmployeeId = 7, Timestamp = Monday.AddDays(day).ToDateTime(new(hour, minute)), PunchType = type };
        AttendanceLog[] punches = [Punch(0, 8, 30, 0), Punch(0, 19, 0, 1), Punch(1, 7, 50, 0), Punch(1, 16, 0, 1), Punch(3, 20, 0, 0), Punch(4, 5, 0, 1)];

        string[][] CellsOf(bool isFormula)
        {
            var policy = new AttendancePolicy { UseExcelFormula = isFormula };
            var rows = AttendanceRun.Calculate(entries, punches, [], policy, Monday, Monday.AddDays(3)).Summaries;
            using var engine = new ExcelEngine();
            var sheet = engine.Excel.Workbooks.Open(new MemoryStream(AttendanceWorkbook.Build(new(Monday, Monday.AddDays(3), rows, policy)))).Worksheets["Packing"];
            sheet.EnableSheetCalculations();
            sheet.UsedCells.Any(c => c.HasFormula && c.Row == 2).Should().Be(isFormula);
            return [.. sheet.UsedRange.Rows.Select(r => r.Cells.Select(c => c.HasFormula ? c.CalculatedValue : c.HasNumber ? c.Number.ToString(CultureInfo.InvariantCulture) : c.DisplayText).Select(Rounded).ToArray())];
        }

        CellsOf(isFormula: true).Should().BeEquivalentTo(CellsOf(isFormula: false), options => options.WithStrictOrdering());
    }

    // To a thousandth of an hour: a formula's figure is a double. A blank and a 0, which the sheet draws as nothing, are one.
    private static string Rounded(string? cell) =>
        double.TryParse(cell, CultureInfo.InvariantCulture, out var number) ? (Math.Round(number, 4, MidpointRounding.AwayFromZero) is var n && n == 0 ? string.Empty : n.ToString("0.####", CultureInfo.InvariantCulture)) : cell ?? string.Empty;
}
