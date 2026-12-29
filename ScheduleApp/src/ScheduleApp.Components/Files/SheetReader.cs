using System.Globalization;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Components.Files;

/// <summary>
/// Reads a sheet a row at a time, by its column headings. What's wrong with a row is collected rather than thrown, so all of
/// it is told at once; nothing of the workbook is taken while anything is.
/// </summary>
internal sealed class SheetReader
{
    private const int MostTold = 8;

    private readonly IWorksheet _sheet;
    private readonly Dictionary<string, int> _columns = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _errors = [];

    public SheetReader(IWorksheet sheet, params IReadOnlyList<string> required)
    {
        _sheet = sheet;
        for (var column = 1; column <= sheet.UsedRange.LastColumn; column++)
        {
            _columns.TryAdd(sheet.Range[1, column].DisplayText.Trim(), column);
        }

        if (required.Where(heading => !_columns.ContainsKey(heading)).ToList() is { Count: > 0 } missing)
        {
            throw new BusinessRuleException($"The sheet {sheet.Name} has no column {string.Join(", ", missing)}.");
        }
    }

    /// <summary>The row being read, as Excel numbers it.</summary>
    public int Row { get; private set; } = 1;

    /// <summary>The sheet of that name, or else the workbook's first.</summary>
    public static IWorksheet SheetOf(IWorkbook workbook, string name) =>
        workbook.Worksheets.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? workbook.Worksheets[0];

    /// <summary>Goes to the next row with anything in it; false after the last.</summary>
    public bool Next()
    {
        while (++Row <= _sheet.UsedRange.LastRow)
        {
            if (_columns.Values.Any(column => !_sheet.Range[Row, column].IsBlank))
            {
                return true;
            }
        }

        return false;
    }

    public void Refuse(string why) => _errors.Add($"Row {Row}: {why}");

    /// <summary>Throws what was wrong, if anything was.</summary>
    public void Finish()
    {
        if (_errors.Count > 0)
        {
            var more = _errors.Count > MostTold ? $"\nAnd {_errors.Count - MostTold} more." : null;
            throw new BusinessRuleException($"Nothing was brought in.\n{string.Join('\n', _errors.Take(MostTold))}{more}");
        }
    }

    public string? Text(string heading) => CellOf(heading)?.DisplayText.Trim() is { Length: > 0 } text ? text : null;

    public string RequiredText(string heading) => Required(Text(heading), heading) ?? string.Empty;

    public int RequiredWhole(string heading)
    {
        if (Required(Text(heading), heading) is null)
        {
            return 0;
        }

        if (NumberOf(CellOf(heading)!) is { } number && number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue)
        {
            return (int)number;
        }

        Refuse($"{heading} \"{Text(heading)}\" isn't a whole number.");
        return 0;
    }

    /// <summary>An amount, 0 or more; null for a blank.</summary>
    public decimal? Amount(string heading)
    {
        if (Text(heading) is not { } text)
        {
            return null;
        }

        if (NumberOf(CellOf(heading)!) is not { } amount)
        {
            Refuse($"{heading} \"{text}\" isn't a number.");
            return null;
        }

        if (amount < 0)
        {
            Refuse($"{heading} can't be below zero.");
        }

        return amount;
    }

    public bool? Answer(string heading)
    {
        switch (Text(heading)?.ToUpperInvariant())
        {
            case null:
                return null;
            case "TRUE" or "YES" or "1":
                return true;
            case "FALSE" or "NO" or "0":
                return false;
            default:
                Refuse($"{heading} \"{Text(heading)}\" isn't Yes or No.");
                return null;
        }
    }

    public DateOnly? Date(string heading)
    {
        if (Text(heading) is not { } text)
        {
            return null;
        }

        if (DayOf(CellOf(heading)!) is { } day)
        {
            return day;
        }

        Refuse($"{heading} \"{text}\" isn't a date.");
        return null;
    }

    public TimeOnly? Time(string heading)
    {
        if (Text(heading) is not { } text)
        {
            return null;
        }

        if (TimeOf(CellOf(heading)!) is { } time)
        {
            return time;
        }

        Refuse($"{heading} \"{text}\" isn't a time.");
        return null;
    }

    public T? Required<T>(T? value, string heading)
    {
        if (value is null && Text(heading) is null)
        {
            Refuse($"{heading} is needed.");
        }

        return value;
    }

    private IRange? CellOf(string heading) => _columns.TryGetValue(heading, out var column) ? _sheet.Range[Row, column] : null;

    // A formula's cell has the result Excel last worked out.
    private static double RawOf(IRange cell) => cell.HasFormula ? cell.FormulaNumberValue : cell.HasDateTime ? cell.DateTime.ToOADate() : cell.HasNumber ? cell.Number : double.NaN;

    // To the 15 digits Excel keeps, which leaves the double's noise behind.
    private static decimal? NumberOf(IRange cell) => RawOf(cell) is var number && double.IsFinite(number)
        ? decimal.Parse(number.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture)
        : decimal.TryParse(cell.DisplayText, NumberStyles.Number, CultureInfo.CurrentCulture, out var typed) ? typed : null;

    private static DateOnly? DayOf(IRange cell) => RawOf(cell) is >= 1 and < 2_958_466 and var number
        ? DateOnly.FromDateTime(DateTime.FromOADate(number))
        : DateOnly.TryParse(cell.DisplayText, CultureInfo.CurrentCulture, out var typed) ? typed : null;

    // Excel's time is a part of a day, which seldom comes to a whole second exactly.
    private static TimeOnly? TimeOf(IRange cell) => RawOf(cell) is >= 0 and < 2_958_466 and var number
        ? TimeOnly.FromTimeSpan(TimeSpan.FromSeconds(Math.Round((number - Math.Floor(number)) * 86_400, MidpointRounding.AwayFromZero) % 86_400))
        : TimeOnly.TryParse(cell.DisplayText, CultureInfo.CurrentCulture, out var typed) ? typed : null;
}
