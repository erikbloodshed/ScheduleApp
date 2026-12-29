using System.Globalization;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// A report's table (ReportTable), a LineGrid only to read: its order, filters and hidden columns are kept under its key
/// between visits, and what's made of it (IReportTable) is every row as it's shown, drawn or not. The table itself is
/// LineGrid's tests'.
/// </summary>
public class ReportTableTests
{
    private sealed record Line(string Item, string Category, DateOnly On, decimal? Cost);

    private const string ColumnsList = "costs-columns";

    private static readonly DateOnly Day = new(2026, 12, 9);

    private readonly TableRows<Line> _rows = [];

    private readonly IReadOnlyList<LineColumn<Line>> _columns =
    [
        new("Item", l => l.Item),
        new("Category", l => l.Category) { Filters = true },
        new("On", l => l.On) { Format = "MMM d, yyyy" },
        new("Cost", l => l.Cost) { IsNumber = true, Format = "N2" },
    ];

    public ReportTableTests() => _rows.ReplaceWith(
    [
        new("Flour", "Dry Goods", Day, 5m),
        new("Eggs", "Dairy", Day.AddDays(1), null),
        new("Butter", "Dairy", Day.AddDays(2), 1234.5m),
    ]);

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IViewStateStore>(new InMemoryViewStateStore());
        return context;
    }

    private IRenderedComponent<ReportTable<Line>> Show(BunitContext context, string key = "costs") => context.Render<ReportTable<Line>>(parameters => parameters
        .Add(t => t.Rows, _rows).Add(t => t.Columns, _columns).Add(t => t.Key, key).Add(t => t.CssClass, "report-costs").Add(t => t.ColumnsList, ColumnsList));

    private static string[] Items(IRenderedComponent<ReportTable<Line>> table) => [.. table.FindAll("tbody tr:not(.fill-row)").Select(row => row.Children[0].TextContent)];

    private static async Task ShowDairyByItemAsync(IRenderedComponent<ReportTable<Line>> table)
    {
        await table.FindAll(".sort-heading")[0].ClickAsync(new());
        await table.Find("button[aria-label='Filter Category']").ClickAsync(new());
        await table.FindAll(".line-filter input[type=checkbox]")[1].ChangeAsync(new() { Value = true });
    }

    [Test]
    public async Task It_is_as_it_was_left_under_its_own_key()
    {
        await using var context = NewContext();
        var table = Show(context);
        Items(table).Should().Equal("Flour", "Eggs", "Butter");

        await ShowDairyByItemAsync(table);

        Items(Show(context)).Should().Equal("Butter", "Eggs");
        Items(Show(context, key: "another")).Should().Equal("Flour", "Eggs", "Butter");
    }

    [Test]
    public async Task What_is_made_of_it_is_every_row_as_shown_drawn_or_not()
    {
        await using var context = NewContext();
        _rows.ReplaceWith([.. _rows, .. Enumerable.Range(1, 200).Select(n => new Line($"Cream {n:000}", "Dairy", Day, n))]);
        var table = Show(context);
        await ShowDairyByItemAsync(table);
        Items(table).Length.Should().BeLessThan(202, "only the rows in view are drawn");

        IReportTable report = table.Instance;

        report.Columns.Select(c => (c.Title, c.IsNumber, c.Format)).Should().Equal(
            ("Item", false, null), ("Category", false, null), ("On", false, "MMM d, yyyy"), ("Cost", true, "N2"));
        report.Cells().Should().HaveCount(202);
        report.Cells()[0].Should().Equal("Butter", "Dairy", Day.AddDays(2).ToString("MMM d, yyyy", CultureInfo.CurrentCulture), 1234.5m.ToString("N2", CultureInfo.CurrentCulture));
        report.Cells()[^1].Should().Equal("Eggs", "Dairy", Day.AddDays(1).ToString("MMM d, yyyy", CultureInfo.CurrentCulture), "");

        using var engine = new ExcelEngine();
        using var file = new MemoryStream(report.Workbook("Costs"));
        var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
        (sheet.Name, sheet.Range[2, 1].Text, sheet.Range[203, 1].Text).Should().Be(("Costs", "Butter", "Eggs"));
    }

    [Test]
    public async Task What_is_made_of_it_has_only_the_columns_showing()
    {
        await using var context = NewContext();
        var table = Show(context);

        await table.FindAll($"#{ColumnsList} input")[2].ChangeAsync(new() { Value = false });

        IReportTable report = table.Instance;
        report.Columns.Select(c => c.Title).Should().Equal("Item", "On", "Cost");
        report.Cells()[1].Should().Equal("Eggs", Day.AddDays(1).ToString("MMM d, yyyy", CultureInfo.CurrentCulture), "");
        ((IReportTable)Show(context).Instance).Columns.Should().HaveCount(3, "it's as it was left");
    }

    [Test]
    public async Task Its_lines_are_picked_and_told_as_the_tables()
    {
        await using var context = NewContext();
        IReadOnlyList<Line>? picked = null;
        var table = context.Render<ReportTable<Line>>(parameters => parameters
            .Add(t => t.Rows, _rows).Add(t => t.Columns, _columns).Add(t => t.Key, "costs").Add(t => t.CssClass, "report-costs")
            .Add(t => t.SelectedItems, [_rows[0]]).Add(t => t.SelectedItemsChanged, lines => picked = lines));
        table.FindAll("tr.selected").Should().ContainSingle();

        await table.FindAll("tbody tr")[1].ClickAsync(new() { Detail = 1, CtrlKey = true });

        picked.Should().Equal(_rows[0], _rows[1]);
        table.Instance.LinesShown().Should().Equal(_rows);
    }

    [Test]
    public void A_row_is_as_high_as_the_style_sheets_unless_the_app_says_otherwise()
    {
        var css = File.ReadAllText(StyleSheet());

        css.Should().Contain(string.Create(CultureInfo.InvariantCulture, $"--control-height: {new ReportTable<Line>().RowHeight}px;"));
    }

    private static string StyleSheet([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../../src/Tinapayan.Shared.Components/wwwroot/base.css"));
}
