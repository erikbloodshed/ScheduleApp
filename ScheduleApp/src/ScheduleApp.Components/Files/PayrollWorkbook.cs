using Syncfusion.XlsIO;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Payroll;

namespace ScheduleApp.Components.Files;

/// <summary>A payroll as a workbook: a row for each employee, by department then name, and the totals under them.</summary>
public static class PayrollWorkbook
{
    private const string HoursFormat = "0.00";

    /// <summary>A column, what an employee has in it, and whether it's added up at the foot.</summary>
    private sealed record PayColumn(string Heading, double Width, string? Format, Func<PayrollResult, object> Of, bool IsSummed = true);

    private static readonly PayColumn[] Figures =
    [
        new("Work Days", 10, "0", r => r.WorkDays),
        new("Basic Pay", 13, Xls.Amount, r => r.ComputedGrossPay[0].Amount),
        new("Overtime Hours", 11, HoursFormat, r => r.OvertimeHours),
        new("Overtime", 13, Xls.Amount, r => r.ComputedGrossPay[1].Amount),
        new("Night Diff Hours", 11, HoursFormat, r => r.NightDiffHours),
        new("Night Diff", 13, Xls.Amount, r => r.ComputedGrossPay[2].Amount),
        new("Rest Day Hours", 11, HoursFormat, r => r.RestDayHours),
        new("Rest Day Pay", 13, Xls.Amount, r => r.RestDayPayAmount),
        new("Holiday Pay", 13, Xls.Amount, r => r.HolidayPayAmount),
        new("Premium Pay", 13, Xls.Amount, r => Sum(r.GrossPayAdjustmentGroups, PayrollAdjustmentType.PremiumHoliday)),
        new("Allowance", 13, Xls.Amount, r => Sum(r.GrossPayAdjustmentGroups, PayrollAdjustmentType.Allowance)),
        new("Incentive", 13, Xls.Amount, r => Sum(r.GrossPayAdjustmentGroups, PayrollAdjustmentType.Incentive)),
        new("Total Gross Pay", 14, Xls.Amount, r => r.TotalGrossPay),
        new("Undertime Hours", 11, HoursFormat, r => r.UndertimeHours),
        new("Undertime", 13, Xls.Amount, r => r.UndertimePayAmount),
        new("Undertime Waived", 12, null, r => r.UndertimeWaived ? "Yes" : "No", IsSummed: false),
        new("SSS", 13, Xls.Amount, r => Sum(r.DeductionAdjustmentGroups, PayrollAdjustmentType.SSS)),
        new("PhilHealth", 13, Xls.Amount, r => Sum(r.DeductionAdjustmentGroups, PayrollAdjustmentType.PhilHealth)),
        new("Pag-IBIG", 13, Xls.Amount, r => Sum(r.DeductionAdjustmentGroups, PayrollAdjustmentType.PagIbig)),
        new("Cash Advance", 13, Xls.Amount, r => Sum(r.DeductionAdjustmentGroups, PayrollAdjustmentType.CashAdvance)),
        new("Charges", 13, Xls.Amount, r => Sum(r.DeductionAdjustmentGroups, PayrollAdjustmentType.Charge)),
        new("Total Deductions", 14, Xls.Amount, r => r.TotalDeductions),
        new("Net Pay", 14, Xls.Amount, r => r.NetPay),
    ];

    private static readonly XlsColumn[] Columns =
    [
        new("Employee ID", 13, "0", ExcelHAlign.HAlignCenter), new("Last Name", 18), new("First Name", 16), new("Department", 18),
        .. Figures.Select(f => new XlsColumn(f.Heading, f.Width, f.Format, f.IsSummed ? ExcelHAlign.HAlignRight : ExcelHAlign.HAlignCenter)),
    ];

    private const int FirstFigure = 5;

    public static byte[] Build(PayrollSheet payroll)
    {
        ArgumentNullException.ThrowIfNull(payroll);
        var employees = payroll.Employees.ToDictionary(e => e.Pin);
        var departments = payroll.Departments.ToDictionary(d => d.Id, d => d.Name);
        var rows = payroll.Results
            .Select(result =>
            {
                var employee = employees.GetValueOrDefault(result.EmployeeId);
                return (Result: result, Employee: employee, Department: employee?.DepartmentId is { } id ? departments.GetValueOrDefault(id) : null);
            })
            .OrderBy(r => r.Department, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.Result.EmployeeName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return Xls.Build([SheetNames.Of($"Salary {payroll.Group.From:MM.dd}-{payroll.Group.To:MM.dd}")], workbook =>
        {
            var sheet = workbook.Worksheets[0];
            sheet.IsGridLinesVisible = false;
            Xls.Head(sheet, Columns);
            var row = 2;
            foreach (var (result, employee, department) in rows)
            {
                sheet.Range[row, 1].Number = result.EmployeeId;
                sheet.Range[row, 2].Text = employee?.LastName ?? result.EmployeeName;
                sheet.Range[row, 3].Text = employee?.FirstName ?? string.Empty;
                sheet.Range[row, 4].Text = department ?? SheetNames.Unassigned;
                for (var f = 0; f < Figures.Length; f++)
                {
                    var cell = sheet.Range[row, FirstFigure + f];
                    if (Figures[f].Of(result) is string text)
                    {
                        cell.Text = text;
                    }
                    else
                    {
                        cell.Number = Convert.ToDouble(Figures[f].Of(result), System.Globalization.CultureInfo.InvariantCulture);
                    }
                }

                if (result.NetPay < 0)
                {
                    sheet.Range[row, Columns.Length].CellStyle.Font.RGBColor = Xls.DarkRed;
                }

                row++;
            }

            sheet.AutoFilters.FilterRange = sheet.Range[1, 1, Math.Max(row - 1, 1), Columns.Length];
            if (rows.Count > 0)
            {
                WriteTotal(sheet, row);
            }

            sheet.Range[2, 1].FreezePanes();
        });
    }

    private static void WriteTotal(IWorksheet sheet, int row)
    {
        sheet.Range[row, 1].Text = "GRAND TOTAL";
        sheet.Range[row, 1, row, 4].Merge();
        for (var f = 0; f < Figures.Length; f++)
        {
            if (Figures[f].IsSummed)
            {
                Xls.Sum(sheet, row, FirstFigure + f, 2, row - 1);
            }
        }

        Xls.PaintTotal(sheet.Range[row, 1, row, Columns.Length]);
    }

    private static decimal Sum(IReadOnlyList<PayrollAdjustmentGroup> groups, PayrollAdjustmentType type) => groups.FirstOrDefault(g => g.Type == type)?.Subtotal ?? 0;
}
