using System.Globalization;
using Syncfusion.Drawing;
using Syncfusion.XlsIO;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Attendance;

namespace ScheduleApp.Components.Files;

/// <summary>
/// The attendance summary as a workbook. A single day is one sheet with everyone; more days are a sheet for each department,
/// each employee's days together with their totals. A day with a scheduled start and end has formulas that work its figures
/// out again from its times, unless Settings → Attendance says figures only.
/// </summary>
public static class AttendanceWorkbook
{
    public static byte[] Build(AttendanceSheet summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var isOneDay = summary.Rows.Select(r => r.ShiftDate).Distinct().Count() <= 1;
        List<(string Name, IReadOnlyList<AttendanceSummary> Rows)> sheets = isOneDay
            ? [("All Employees", summary.Rows)]
            : [.. summary.Rows.GroupBy(r => r.Department).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => (SheetNames.Of(g.Key), (IReadOnlyList<AttendanceSummary>)[.. g]))];
        var layout = new Layout(isOneDay);
        return Xls.Build([.. sheets.Select(s => s.Name)], workbook =>
        {
            for (var s = 0; s < sheets.Count; s++)
            {
                Fill(workbook.Worksheets[s], sheets[s].Rows, summary.Policy, layout);
            }
        });
    }

    private static void Fill(IWorksheet sheet, IReadOnlyList<AttendanceSummary> rows, AttendancePolicy policy, Layout at)
    {
        sheet.IsGridLinesVisible = false;
        Xls.Head(sheet, at.Columns);
        var row = 2;
        foreach (var employee in rows.GroupBy(r => r.EmployeeId))
        {
            var first = row;
            foreach (var day in employee)
            {
                WriteDay(sheet, row, day, at);
                WriteFigures(sheet, row, day, policy, at);
                row++;
            }

            Outline(sheet.Range[first, 1, at.IsOneDay ? row - 1 : row, at.Status]);
            if (!at.IsOneDay)
            {
                sheet.Range[row, 1].Number = employee.Key;
                sheet.Range[row, 2].Text = $"TOTAL — {employee.First().EmployeeName}";
                WriteTotals(sheet, row, [.. employee], first, row - 1, at);
                var total = sheet.Range[row, 1, row, at.Status];
                total.CellStyle.Font.Bold = true;
                total.CellStyle.Font.RGBColor = Xls.Rose;
                sheet.Range[row, 2, row, at.Date].Merge();
                row += 2;
            }
        }

        if (at.IsOneDay && rows.Count > 0)
        {
            sheet.Range[row + 1, 1].Text = "GRAND TOTAL — All Employees";
            WriteTotals(sheet, row + 1, rows, 2, row - 1, at);
            Xls.PaintTotal(sheet.Range[row + 1, 1, row + 1, at.Status]);
            sheet.Range[row + 1, 1, row + 1, at.Date].Merge();
        }

        sheet.Range[2, at.CheckIn].FreezePanes();
    }

    private static void WriteDay(IWorksheet sheet, int row, AttendanceSummary day, Layout at)
    {
        sheet.Range[row, 1].Number = day.EmployeeId;
        sheet.Range[row, 2].Text = day.EmployeeName;
        if (at.IsOneDay)
        {
            sheet.Range[row, at.Department].Text = day.Department;
        }

        sheet.Range[row, at.Type].Text = day.ScheduleType.ToText();
        sheet.Range[row, at.Date].DateTime = day.ShiftDate.ToDateTime(TimeOnly.MinValue);
        sheet.Range[row, at.Date].NumberFormat = Xls.Day;
        if (day.Status != PunchStatus.Leave)
        {
            if (day.HasScheduledWindow || (day.ScheduleType == ScheduleType.Flexible && day.CheckIn != default))
            {
                sheet.Range[row, at.CheckIn].Number = Xls.PartOfDay(day.CheckIn);
            }

            if (day.HasScheduledWindow)
            {
                sheet.Range[row, at.CheckOut].Number = Xls.PartOfDay(day.CheckOut);
            }

            if (day.Span is { } span)
            {
                sheet.Range[row, at.Span].Number = (double)span;
            }
        }

        WritePunch(sheet.Range[row, at.ClockIn], day.ClockIn, day.ClockInIsManual);
        WritePunch(sheet.Range[row, at.ClockOut], day.ClockOut, day.ClockOutIsManual);
        sheet.Range[row, at.Status].Text = day.Status.ToText();
        if (ColourOf(day.Status) is { } colour)
        {
            sheet.Range[row, 1, row, at.Status].CellStyle.Font.RGBColor = colour;
        }
    }

    private static void WritePunch(IRange cell, TimeOnly? time, bool isManual)
    {
        if (time is not { } at)
        {
            return;
        }

        cell.Number = Xls.PartOfDay(at);
        if (isManual)
        {
            cell.CellStyle.Font.Italic = true;
            cell.CellStyle.Font.RGBColor = Xls.RosyBrown;
            cell.AddComment().Text = "A manual entry: Manual Entries has who made it and why.";
        }
    }

    private static void WriteFigures(IWorksheet sheet, int row, AttendanceSummary day, AttendancePolicy policy, Layout at)
    {
        if (day.Status == PunchStatus.Leave)
        {
            return;
        }

        if (policy.UseExcelFormula && day.HasScheduledWindow && day.ScheduleType != ScheduleType.RestDay)
        {
            WriteFormulas(sheet, row, day, policy, at);
            return;
        }

        Set(at.WorkDay, day.WorkDay ?? 0);
        SetLength(at.LateIn, day.LateInDuration);
        SetLength(at.EarlyOut, day.EarlyOutDuration);
        SetLength(at.Remain, day.RemainDuration);
        Set(at.RemainHours, day.RemainHours);
        SetLength(at.Overtime, day.OvertimeDuration);
        Set(at.OvertimeHours, day.OvertimeHours);
        SetLength(at.NightDiff, day.NightDiffDuration);
        Set(at.NightDiffHours, day.NightDiffHours);

        void Set(int column, decimal figure)
        {
            if (figure > 0)
            {
                sheet.Range[row, column].Number = (double)figure;
            }
        }

        void SetLength(int column, TimeSpan length)
        {
            if (length > TimeSpan.Zero)
            {
                sheet.Range[row, column].Number = length.TotalDays;
            }
        }
    }

    private static void WriteFormulas(IWorksheet sheet, int row, AttendanceSummary day, AttendancePolicy policy, Layout at)
    {
        string Cell(int column) => $"{Xls.Letter(column)}{row}";
        var (start, end, span, clockIn, clockOut) = (Cell(at.CheckIn), Cell(at.CheckOut), Cell(at.Span), Cell(at.ClockIn), Cell(at.ClockOut));

        // Each time as a part of the shift's own day: an end, or a clock-out, before its start is the next day's.
        var ends = $"IF({end}<{start},{end}+1,{end})";
        var cameIn = $"IF({clockIn}-{start}>0.75,{clockIn}-1,{clockIn})";
        var wentOut = $"IF({clockOut}<IF({clockIn}<>\"\",{cameIn},{start}),{clockOut}+1,{clockOut})";
        var overtimeGrace = Part(policy.ClockOutGracePeriod / 24);
        var lateGrace = Part(policy.LateInEarlyOutGraceMinutes / 1440);
        var from = policy.CapEarlyClockIn ? $"MAX({cameIn},{start})" : cameIn;
        var to = $"IF(AND({wentOut}>={ends},{wentOut}<{ends}+{overtimeGrace}),{ends},{wentOut})";
        var hasBoth = $"AND({clockIn}<>\"\",{clockOut}<>\"\")";

        Put(at.WorkDay, $"IF(AND({span}<>\"\",{span}>0),IF({hasBoth},MIN(MAX({to}-{from},0)*24/{span},1),0),\"\")");
        var (late, early) = ($"MAX({from}-{start},0)", $"MAX({ends}-{to},0)");
        Put(at.LateIn, $"IF({clockIn}<>\"\",IF({late}>{lateGrace},{late},0),0)");
        Put(at.EarlyOut, $"IF({clockOut}<>\"\",IF({early}>{lateGrace},{early},0),0)");
        Put(at.Remain, $"SUM({Cell(at.LateIn)},{Cell(at.EarlyOut)})");
        Put(at.RemainHours, $"{Cell(at.Remain)}*24");
        var over = policy.StrictOvertimeFromShiftEnd ? $"({wentOut}-{ends})*24" : $"MAX(({to}-{from})*24-{span},0)";
        Put(at.Overtime, $"IF({clockOut}<>\"\",IF({wentOut}<{ends}+{overtimeGrace},0,{over})/24,0)");
        Put(at.OvertimeHours, $"{Cell(at.Overtime)}*24");
        if (day.ScheduleType == ScheduleType.OfficialBusiness)
        {
            return;
        }

        var nightFrom = (decimal)policy.NightDiffStart.Ticks / TimeSpan.TicksPerDay;
        var nightTo = (decimal)policy.NightDiffEnd.Ticks / TimeSpan.TicksPerDay;
        nightTo = nightTo <= nightFrom ? nightTo + 1 : nightTo;
        Put(at.NightDiff, $"IF({hasBoth},{NightOf(nightFrom, nightTo)}+{NightOf(nightFrom - 1, nightTo - 1)},0)");
        Put(at.NightDiffHours, $"{Cell(at.NightDiff)}*24");

        string NightOf(decimal opens, decimal closes) => $"MAX(ROUND(MIN({to},{Part(closes)})-MAX({from},{Part(opens)}),8),0)";

        void Put(int column, string formula) => sheet.Range[row, column].Formula = $"={formula}";

        static string Part(decimal ofDay) => ofDay.ToString("0.###############", CultureInfo.InvariantCulture);
    }

    private static void WriteTotals(IWorksheet sheet, int row, IReadOnlyList<AttendanceSummary> days, int first, int last, Layout at)
    {
        for (var column = at.WorkDay; column < at.Status; column++)
        {
            Xls.Sum(sheet, row, column, first, last);
        }

        var counts = AttendanceDayStatus.ByDay(days).CountBy(s => s).ToDictionary();
        int Of(PunchStatus status) => counts.GetValueOrDefault(status);
        sheet.Range[row, at.Status].Text = string.Join(" | ", new[]
        {
            $"{Of(PunchStatus.Complete)}C", $"{Of(PunchStatus.Partial)}P", $"{Of(PunchStatus.Absent) + Of(PunchStatus.Leave)}A",
            Of(PunchStatus.OfficialBusiness) is > 0 and var business ? $"{business}OB" : null, Of(PunchStatus.RestDay) is > 0 and var rest ? $"{rest}RD" : null,
        }.OfType<string>());
    }

    private static void Outline(IRange range) => range.BorderAround(ExcelLineStyle.Thin, Xls.LightPink);

    private static Color? ColourOf(PunchStatus status) => status switch
    {
        PunchStatus.Absent => Xls.DarkRed,
        PunchStatus.Partial => Xls.Coral,
        PunchStatus.Leave => Xls.RosyBrown,
        PunchStatus.OfficialBusiness => Xls.Purple,
        PunchStatus.RestDay => Xls.Teal,
        _ => null,
    };

    /// <summary>Where each column is: the department has one only on the sheet with everyone.</summary>
    private sealed class Layout(bool isOneDay)
    {
        private readonly int _more = isOneDay ? 1 : 0;

        public bool IsOneDay => isOneDay;

        public int Department { get; } = 3;

        public int Type => 3 + _more;

        public int Date => 4 + _more;

        public int CheckIn => 5 + _more;

        public int CheckOut => 6 + _more;

        public int Span => 7 + _more;

        public int ClockIn => 8 + _more;

        public int ClockOut => 9 + _more;

        public int WorkDay => 10 + _more;

        public int LateIn => 11 + _more;

        public int EarlyOut => 12 + _more;

        public int Remain => 13 + _more;

        public int RemainHours => 14 + _more;

        public int Overtime => 15 + _more;

        public int OvertimeHours => 16 + _more;

        public int NightDiff => 17 + _more;

        public int NightDiffHours => 18 + _more;

        public int Status => 19 + _more;

        public IReadOnlyList<XlsColumn> Columns { get; } =
        [
            new("Id", 7, "0", ExcelHAlign.HAlignCenter), new("Name", 24),
            .. isOneDay ? [new XlsColumn("Department", 18)] : Array.Empty<XlsColumn>(),
            new("Type", 15), new("ShiftDate", 14, Xls.Day),
            Right("CheckIn", Xls.ClockTime), Right("CheckOut", Xls.ClockTime), Right("Span", Xls.Hours), Right("ClockIn", Xls.ClockTime), Right("ClockOut", Xls.ClockTime),
            Right("WorkDay", Xls.Hours), Right("LateIn_T", Xls.Length), Right("EarlyOut_T", Xls.Length), Right("Remain_T", Xls.Length), Right("Remain_H", Xls.Hours),
            Right("Overtime_T", Xls.Length), Right("Overtime_H", Xls.Hours), Right("NightDiff_T", Xls.Length), Right("NightDiff_H", Xls.Hours),
            new("Status", 20),
        ];

        private static XlsColumn Right(string heading, string format) => new(heading, 13, format, ExcelHAlign.HAlignRight);
    }
}
