using Syncfusion.XlsIO;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.Components.Files;

/// <summary>
/// The schedule as a workbook, which can be changed in Excel and brought in again: a sheet for each department, and a row for
/// each run of days alike. A split shift has a row for each of its windows, one under another. FirstName holds the whole name.
/// </summary>
public static class ScheduleWorkbook
{
    private const string Id = "Id";
    private const string Name = "FirstName";
    private const string Type = "ScheduleType";
    private const string Start = "StartDate";
    private const string End = "EndDate";
    private const string WorkTime = "WorkTime";
    private const string TimeIn = "TimeIn";
    private const string TimeOut = "TimeOut";
    private const string InBefore = "ClockInBufferBefore";
    private const string InAfter = "ClockInBufferAfter";
    private const string OutBefore = "ClockOutBufferBefore";
    private const string OutAfter = "ClockOutBufferAfter";
    private const string DateFormat = "m/d/yyyy";

    private static readonly XlsColumn[] Columns =
    [
        new(Id, 8, "0", ExcelHAlign.HAlignCenter), new(Name, 28), new(Type, 16),
        new(Start, 13, DateFormat, ExcelHAlign.HAlignRight), new(End, 13, DateFormat, ExcelHAlign.HAlignRight),
        new(WorkTime, 11, "0.00", ExcelHAlign.HAlignRight), new(TimeIn, 12, Xls.ClockTime, ExcelHAlign.HAlignRight), new(TimeOut, 12, Xls.ClockTime, ExcelHAlign.HAlignRight),
        new(InBefore, 20, "0.##", ExcelHAlign.HAlignRight), new(InAfter, 20, "0.##", ExcelHAlign.HAlignRight),
        new(OutBefore, 21, "0.##", ExcelHAlign.HAlignRight), new(OutAfter, 21, "0.##", ExcelHAlign.HAlignRight),
    ];

    /// <summary>A run of days alike.</summary>
    private sealed record Run(DateOnly From, DateOnly To, DayShape Shape);

    public static byte[] Build(ScheduleSheet schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        var days = schedule.Days.ToLookup(d => d.Pin);
        var staff = schedule.Employees.Where(e => days.Contains(e.Pin)).OrderBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToLookup(e => e.DepartmentId);
        List<(string Name, IEnumerable<EmployeeListItem> Staff)> sheets =
            [.. schedule.Departments.Where(d => staff.Contains(d.Id)).Select(d => (SheetNames.Of(d.Name), staff[d.Id]))];
        if (staff.Contains(null) || sheets.Count == 0)
        {
            sheets.Add((SheetNames.Unassigned, staff[null]));
        }

        return Xls.Build([.. sheets.Select(s => s.Name)], workbook =>
        {
            for (var s = 0; s < sheets.Count; s++)
            {
                var sheet = workbook.Worksheets[s];
                Xls.Head(sheet, Columns);
                var row = 2;
                foreach (var employee in sheets[s].Staff)
                {
                    foreach (var run in RunsOf(days[employee.Pin]))
                    {
                        row = Write(sheet, row, employee, run);
                    }
                }

                sheet.Range[2, 1].FreezePanes();
            }
        });
    }

    public static IReadOnlyList<ScheduleImportEmployee> Read(Stream stream) => Xls.Read(stream, workbook =>
    {
        List<ScheduleImportEmployee> employees = [];
        foreach (var sheet in workbook.Worksheets.Where(s => s.Visibility == WorksheetVisibility.Visible))
        {
            var reader = new SheetReader(sheet, Id, Name, Type, Start, End);
            Dictionary<int, (string LastName, string FirstName, List<Run> Runs)> staff = [];
            var lastPin = 0;
            while (reader.Next())
            {
                var pin = reader.RequiredWhole(Id);
                if (!staff.TryGetValue(pin, out var employee))
                {
                    var name = NameOf(reader.Text(Name) ?? string.Empty);
                    staff[pin] = employee = (name.LastName, name.FirstName, []);
                }

                if (RunOf(reader) is not { } run)
                {
                    continue;
                }

                // Another window of the split shift on the row above.
                if (run.Shape.ScheduleType == ScheduleType.SplitShift && pin == lastPin && employee.Runs is [.., var above]
                    && above.Shape.ScheduleType == ScheduleType.SplitShift && (above.From, above.To, above.Shape.WorkTimeHours) == (run.From, run.To, run.Shape.WorkTimeHours))
                {
                    employee.Runs[^1] = above with { Shape = above.Shape with { Windows = [.. above.Shape.Windows, .. run.Shape.Windows] } };
                }
                else
                {
                    employee.Runs.Add(run);
                }

                lastPin = pin;
            }

            reader.Finish();
            employees.AddRange(staff.Select(e => new ScheduleImportEmployee(
                sheet.Name.Trim(), e.Key, e.Value.LastName, e.Value.FirstName,
                [.. e.Value.Runs.SelectMany(r => Enumerable.Range(0, r.To.DayNumber - r.From.DayNumber + 1).Select(i => new ImportedDay(r.From.AddDays(i), r.Shape)))])));
        }

        return employees;
    });

    private static IEnumerable<Run> RunsOf(IEnumerable<ScheduleDay> days)
    {
        Run? run = null;
        foreach (var day in days.OrderBy(d => d.Date))
        {
            if (run is not null && run.To.AddDays(1) == day.Date && DayText.KeyOf(run.Shape) == DayText.KeyOf(day.Shape))
            {
                run = run with { To = day.Date };
                continue;
            }

            if (run is not null)
            {
                yield return run;
            }

            run = new(day.Date, day.Date, day.Shape);
        }

        if (run is not null)
        {
            yield return run;
        }
    }

    private static int Write(IWorksheet sheet, int row, EmployeeListItem employee, Run run)
    {
        var shape = run.Shape;
        if (shape.Windows.Count > 0)
        {
            foreach (var window in shape.Windows)
            {
                WriteDays(sheet, row, employee, run);
                SetTime(sheet, row, 7, window.TimeIn);
                SetTime(sheet, row, 8, window.TimeOut);
                SetNumbers(sheet, row, 9, window.ClockInBufferHours, window.ClockInBufferHours, window.ClockOutBufferHours, window.ClockOutBufferHours);
                row++;
            }

            return row;
        }

        WriteDays(sheet, row, employee, run);
        if (shape.ScheduleType == ScheduleType.Flexible)
        {
            SetTime(sheet, row, 7, shape.RestrictedTimeIn);
            SetTime(sheet, row, 8, shape.RestrictedTimeOut);
        }
        else
        {
            SetTime(sheet, row, 7, shape.TimeIn);
            sheet.Range[row, 8].Formula = $"=IF(OR(ISBLANK(F{row}),ISBLANK(G{row})),\"\",G{row}+F{row}/24)";
            SetNumbers(sheet, row, 9, shape.ClockInBufferBeforeHours, shape.ClockInBufferAfterHours, shape.ClockOutBufferBeforeHours, shape.ClockOutBufferAfterHours);
        }

        return row + 1;
    }

    private static void WriteDays(IWorksheet sheet, int row, EmployeeListItem employee, Run run)
    {
        sheet.Range[row, 1].Number = employee.Pin;
        sheet.Range[row, 2].Text = $"{employee.LastName}; {employee.FirstName}";
        sheet.Range[row, 3].Text = run.Shape.ScheduleType.ToString();
        sheet.Range[row, 4].DateTime = run.From.ToDateTime(TimeOnly.MinValue);
        sheet.Range[row, 4].NumberFormat = DateFormat;
        sheet.Range[row, 5].DateTime = run.To.ToDateTime(TimeOnly.MinValue);
        sheet.Range[row, 5].NumberFormat = DateFormat;
        SetNumbers(sheet, row, 6, run.Shape.WorkTimeHours);
    }

    private static void SetTime(IWorksheet sheet, int row, int column, TimeOnly? time)
    {
        if (time is { } at)
        {
            sheet.Range[row, column].Number = Xls.PartOfDay(at);
            sheet.Range[row, column].NumberFormat = Xls.ClockTime;
        }
    }

    private static void SetNumbers(IWorksheet sheet, int row, int column, params decimal?[] numbers)
    {
        for (var i = 0; i < numbers.Length; i++)
        {
            if (numbers[i] is { } number)
            {
                sheet.Range[row, column + i].Number = (double)number;
            }
        }
    }

    // "Dela Cruz; Juan", or, as people write it themselves, "Dela Cruz, Juan".
    private static (string LastName, string FirstName) NameOf(string name) =>
        name.Split(name.Contains(';', StringComparison.Ordinal) ? ';' : ',', 2, StringSplitOptions.TrimEntries) is [var last, var first] ? (last, first) : (name, string.Empty);

    private static Run? RunOf(SheetReader reader)
    {
        var from = reader.Required(reader.Date(Start), Start);
        var to = reader.Required(reader.Date(End), End);
        if (from is not { } first || to is not { } last)
        {
            return null;
        }

        if (last < first || last.DayNumber - first.DayNumber > PeriodRules.MaxDays)
        {
            reader.Refuse($"{Start} and {End} aren't a period.");
            return null;
        }

        var type = Enum.TryParse<ScheduleType>(reader.Text(Type), ignoreCase: true, out var read) && Enum.IsDefined(read) ? read : ScheduleType.Normal;
        var shape = new DayShape { ScheduleType = type, WorkTimeHours = reader.Amount(WorkTime) };
        var (timeIn, inBefore, inAfter, outBefore, outAfter) = (reader.Time(TimeIn), reader.Amount(InBefore), reader.Amount(InAfter), reader.Amount(OutBefore), reader.Amount(OutAfter));
        return new(first, last, type switch
        {
            ScheduleType.Flexible => shape with { RestrictedTimeIn = timeIn, RestrictedTimeOut = reader.Time(TimeOut) },
            ScheduleType.SplitShift => shape with
            {
                Windows = timeIn is { } opens && reader.Time(TimeOut) is { } closes ? [new(opens, closes, inBefore ?? inAfter, outBefore ?? outAfter)] : [],
            },
            _ => shape with
            {
                TimeIn = timeIn, ClockInBufferBeforeHours = inBefore, ClockInBufferAfterHours = inAfter, ClockOutBufferBeforeHours = outBefore, ClockOutBufferAfterHours = outAfter,
            },
        });
    }
}
