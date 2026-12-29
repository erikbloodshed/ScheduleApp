using ScheduleApp.Presentation.Employees;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Components.Controls;

namespace ScheduleApp.Components.Files;

/// <summary>The employees as a workbook, which can be changed in Excel and brought in again. A blank leaves what's saved as it is.</summary>
public static class EmployeeWorkbook
{
    private const string SheetName = "Employees";
    private const string Id = "EmployeeId";
    private const string LastName = "LastName";
    private const string FirstName = "FirstName";
    private const string Department = "Department";
    private const string DailyRate = "DailyRate";
    private const string Overtime = "IsOvertimeEligible";
    private const string OvertimePremium = "HasOvertimePremium";
    private const string NightDiff = "HasNightDiff";
    private const string Sss = "SSS";
    private const string PhilHealth = "PhilHealth";
    private const string PagIbig = "PagIBIG";
    private const string PaidLeave = "HasLeaveWithPay";

    public static byte[] Build(EmployeeSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var departments = sheet.Departments.ToDictionary(d => d.Id, d => d.Name);
        return ExcelWorkbook.Build(ExcelSheet.Of<EmployeeDetail>(
            SheetName,
            sheet.Employees,
            new(Id, e => e.Pin, "0"),
            new(LastName, e => e.LastName),
            new(FirstName, e => e.FirstName),
            new(Department, e => e.DepartmentId is { } id ? departments.GetValueOrDefault(id) : null),
            new(DailyRate, e => e.DailyRate, ExcelWorkbook.Money),
            new(Overtime, e => e.QualifiesForOvertime),
            new(OvertimePremium, e => e.ApplyOvertimeRatePercentageByDefault),
            new(NightDiff, e => e.QualifiesForNightDiff),
            new(Sss, e => e.DefaultSss, ExcelWorkbook.Money),
            new(PhilHealth, e => e.DefaultPhilHealth, ExcelWorkbook.Money),
            new(PagIbig, e => e.DefaultPagIbig, ExcelWorkbook.Money),
            new(PaidLeave, e => e.DefaultLeaveIsPaid)));
    }

    public static IReadOnlyList<EmployeeImportRow> Read(Stream stream) => Xls.Read(stream, workbook =>
    {
        var reader = new SheetReader(SheetReader.SheetOf(workbook, SheetName), Id, LastName, FirstName);
        List<EmployeeImportRow> rows = [];
        Dictionary<int, int> rowOf = [];
        while (reader.Next())
        {
            var pin = reader.RequiredWhole(Id);
            if (pin != 0 && !rowOf.TryAdd(pin, reader.Row))
            {
                reader.Refuse($"{Id} {pin} is on row {rowOf[pin]} too.");
            }

            rows.Add(new(
                pin,
                reader.RequiredText(LastName),
                reader.RequiredText(FirstName),
                reader.Text(Department),
                reader.Amount(DailyRate),
                reader.Answer(Overtime),
                reader.Answer(OvertimePremium),
                reader.Answer(NightDiff),
                reader.Amount(Sss),
                reader.Amount(PhilHealth),
                reader.Amount(PagIbig),
                reader.Answer(PaidLeave)));
        }

        reader.Finish();
        return rows;
    });
}
