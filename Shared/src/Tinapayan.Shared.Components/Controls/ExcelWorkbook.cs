using Syncfusion.XlsIO;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>One column of an exported sheet: its heading, each row's value, and how a number shows ("#,##0.00").</summary>
public sealed record ExcelColumn<TRow>(string Header, Func<TRow, object?> Value, string? Format = null);

/// <summary>
/// A value with a look of its own in place of its column's: a number format of its own (the Costing sheet's markup,
/// "(30.0%) 30.00", still a number), or bold (a heading row partway down a sheet).
/// </summary>
public sealed record ExcelCell(object? Value, string? Format = null, bool Bold = false);

/// <summary>One sheet of an exported workbook: its name, and its heading row over its rows' values, column by column.</summary>
public sealed record ExcelSheet(string Name, IReadOnlyList<string> Headers, IReadOnlyList<string?> Formats, IReadOnlyList<object?[]> Rows)
{
    /// <summary>
    /// The rows (by their index in <see cref="Rows"/>) that are another's details, such as a mix's ingredients under it on the
    /// Mixing Sheet: grouped, so Excel can fold each run of them away under the row before it.
    /// </summary>
    public IReadOnlySet<int> DetailRows { get; init; } = new HashSet<int>();

    public static ExcelSheet Of<TRow>(string name, IEnumerable<TRow> rows, params ExcelColumn<TRow>[] columns) => new(
        name,
        [.. columns.Select(c => c.Header)],
        [.. columns.Select(c => c.Format)],
        [.. rows.Select(row => columns.Select(c => c.Value(row)).ToArray())]);
}

/// <summary>
/// A workbook of several sheets, written with Syncfusion XlsIO (which the licence key covers): a plan's
/// sheets, a price simulation, a period's sales.
/// Each sheet has a bold heading row, numbers as numbers in the screen's decimals, and columns as wide as their text.
/// </summary>
public static class ExcelWorkbook
{
    /// <summary>What the Save dialog calls a workbook.</summary>
    public const string Kind = "Excel workbook";

    public const string Money = "#,##0.00";
    public const string Rate = "#,##0.0000";
    public const string Whole = "#,##0";
    public const string OneDecimal = "#,##0.0";

    /// <summary>
    /// A quantity, to two places where it has any: 500 or 2.5. One format can't show both, as "#,##0.##" shows 500 as
    /// "500.", so each cell is given the one its own number needs.
    /// </summary>
    public static ExcelCell Quantity(decimal quantity, bool bold = false) =>
        new(quantity, quantity == decimal.Truncate(quantity) ? Whole : "#,##0.##", bold);

    /// <summary>The day, as a date shows in a sheet whose column says nothing else.</summary>
    private const string DefaultDateFormat = "mmm d, yyyy";

    public static byte[] Build(params ExcelSheet[] sheets) => Build(DefaultDateFormat, sheets);

    /// <summary>The workbook, its dates in <paramref name="dateFormat"/> where their column has no format of its own.</summary>
    public static byte[] Build(string dateFormat, params ExcelSheet[] sheets)
    {
        using var engine = new ExcelEngine();
        var application = engine.Excel;
        application.DefaultVersion = ExcelVersion.Xlsx;
        var workbook = application.Workbooks.Create(sheets.Length);

        for (var s = 0; s < sheets.Length; s++)
        {
            var sheet = sheets[s];
            var worksheet = workbook.Worksheets[s];
            worksheet.Name = sheet.Name;

            for (var c = 0; c < sheet.Headers.Count; c++)
            {
                var heading = worksheet.Range[1, c + 1];
                heading.Text = sheet.Headers[c];
                heading.CellStyle.Font.Bold = true;
            }

            for (var r = 0; r < sheet.Rows.Count; r++)
            {
                for (var c = 0; c < sheet.Headers.Count; c++)
                {
                    Write(worksheet.Range[r + 2, c + 1], sheet.Rows[r][c], sheet.Formats[c], dateFormat);
                }
            }

            GroupDetails(worksheet, sheet);

            if (sheet.Headers.Count > 0)
            {
                worksheet.UsedRange.AutofitColumns();
                worksheet.Range[1, 1, 1, sheet.Headers.Count].FreezePanes();
            }
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>Each run of detail rows grouped under the row above it, which Excel shows open, with its fold.</summary>
    private static void GroupDetails(IWorksheet worksheet, ExcelSheet sheet)
    {
        for (var r = 0; r < sheet.Rows.Count; r++)
        {
            if (!sheet.DetailRows.Contains(r))
            {
                continue;
            }

            var first = r;
            while (r + 1 < sheet.Rows.Count && sheet.DetailRows.Contains(r + 1))
            {
                r++;
            }

            worksheet.Range[first + 2, 1, r + 2, Math.Max(1, sheet.Headers.Count)].Group(ExcelGroupBy.ByRows);
        }
    }

    private static void Write(IRange cell, object? value, string? format, string dateFormat)
    {
        switch (value)
        {
            case null:
                break;
            case ExcelCell own:
                cell.CellStyle.Font.Bold = own.Bold;
                Write(cell, own.Value, own.Format ?? format, dateFormat);
                break;
            case decimal or double or float or int or long:
                cell.Number = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
                if (format is not null)
                {
                    cell.NumberFormat = format;
                }

                break;
            case DateTime date:
                cell.DateTime = date;
                cell.NumberFormat = format ?? dateFormat;
                break;
            default:
                cell.Text = value.ToString();
                break;
        }
    }
}
