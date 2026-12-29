namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// The table of a report (<see cref="ReportTable{TRow}"/>), whatever its rows are, as it's shown: what an app saves and prints
/// of it.
/// </summary>
public interface IReportTable
{
    /// <summary>An Excel workbook of one sheet, <paramref name="title"/>.</summary>
    byte[] Workbook(string title);

    /// <summary>The columns showing, left to right.</summary>
    IReadOnlyList<ILineColumn> Columns { get; }

    /// <summary>Every row its filters leave, in its order, drawn or not: a text for each of <see cref="Columns"/>.</summary>
    IReadOnlyList<IReadOnlyList<string>> Cells();
}
