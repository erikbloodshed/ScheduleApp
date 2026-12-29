using Syncfusion.Drawing;
using Syncfusion.XlsIO;

namespace ScheduleApp.Components.Files;

/// <summary>What the app's workbooks have in common: how they're opened, made and coloured.</summary>
internal static class Xls
{
    public const string Amount = "#,##0.00";
    public const string Day = "m/dd/yy ddd";
    public const string ClockTime = "h:mm AM/PM";
    public const string Length = "[h]:mm;-[h]:mm;;@";
    public const string Hours = "_* #,##0.00_-;_* (#,##0.00);;@";

    public static readonly Color Rose = Color.FromArgb(243, 58, 106);
    public static readonly Color LightPink = Color.FromArgb(255, 182, 193);
    public static readonly Color DarkRed = Color.FromArgb(192, 0, 0);
    public static readonly Color Coral = Color.FromArgb(255, 127, 80);
    public static readonly Color RosyBrown = Color.FromArgb(175, 143, 126);
    public static readonly Color Purple = Color.FromArgb(124, 58, 237);
    public static readonly Color Teal = Color.FromArgb(13, 148, 136);

    /// <summary>A workbook with a sheet for each name, filled in by <paramref name="fill"/>.</summary>
    public static byte[] Build(IReadOnlyList<string> sheets, Action<IWorkbook> fill)
    {
        using var engine = new ExcelEngine();
        engine.Excel.DefaultVersion = ExcelVersion.Xlsx;
        var workbook = engine.Excel.Workbooks.Create([.. sheets]);
        fill(workbook);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static T Read<T>(Stream stream, Func<IWorkbook, T> read)
    {
        using var engine = new ExcelEngine();
        engine.Excel.DefaultVersion = ExcelVersion.Xlsx;
        return read(engine.Excel.Workbooks.Open(stream));
    }

    /// <summary>The headings over the columns, each as wide as it's told and with its format down it.</summary>
    public static void Head(IWorksheet sheet, IReadOnlyList<XlsColumn> columns)
    {
        for (var c = 0; c < columns.Count; c++)
        {
            var column = columns[c];
            sheet.SetColumnWidth(c + 1, column.Width);
            var style = sheet.Columns.Length > c ? sheet.Range[1, c + 1].EntireColumn.CellStyle : sheet.Range[1, c + 1].CellStyle;
            style.Font.Size = 12;
            style.HorizontalAlignment = column.Align;
            if (column.Format is { } format)
            {
                style.NumberFormat = format;
            }

            sheet.Range[1, c + 1].Text = column.Heading;
        }

        var head = sheet.Range[1, 1, 1, columns.Count];
        head.NumberFormat = "@";
        head.HorizontalAlignment = ExcelHAlign.HAlignCenter;
        head.CellStyle.Font.Bold = true;
        head.CellStyle.Font.RGBColor = Color.White;
        head.CellStyle.Color = Rose;
        head.BorderInside(ExcelLineStyle.Thin, LightPink);
    }

    /// <summary>A time as Excel has one: the part of the day gone by.</summary>
    public static double PartOfDay(TimeOnly time) => time.ToTimeSpan().TotalDays;

    /// <summary>A column's letters: A, Z, AA.</summary>
    public static string Letter(int column) => column <= 26 ? $"{(char)('A' + column - 1)}" : $"{Letter((column - 1) / 26)}{Letter(((column - 1) % 26) + 1)}";

    /// <summary>Sums a column's rows into the cell.</summary>
    public static void Sum(IWorksheet sheet, int row, int column, int first, int last) =>
        sheet.Range[row, column].Formula = $"=SUM({Letter(column)}{first}:{Letter(column)}{last})";

    /// <summary>White on rose, for a sheet's last total.</summary>
    public static void PaintTotal(IRange row)
    {
        row.CellStyle.Font.Bold = true;
        row.CellStyle.Font.RGBColor = Color.White;
        row.CellStyle.Color = Rose;
    }
}

internal sealed record XlsColumn(string Heading, double Width, string? Format = null, ExcelHAlign Align = ExcelHAlign.HAlignLeft);
