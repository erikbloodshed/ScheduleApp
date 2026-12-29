using System.Collections.ObjectModel;
using System.ComponentModel;
using AwesomeAssertions;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// LineGrid: the tables typed straight into. The add row is a draft that joins the lines the moment it's typed into,
/// and never otherwise.
/// </summary>
public class LineGridTests
{
    private sealed class Line : INotifyPropertyChanged
    {
        private string? _name;
        private decimal _cost;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string? Name
        {
            get => _name;
            set
            {
                _name = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        }

        /// <summary>A figure the screen works out, which changes without anything being typed.</summary>
        public decimal Cost
        {
            get => _cost;
            set
            {
                _cost = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Cost)));
            }
        }
    }

    /// <summary>A screen's form as the table sees it: the undo steps it opens and closes, and how the lines stood in each.</summary>
    private sealed class Form(ObservableCollection<Line> lines) : IUndoRecorder
    {
        public int FormVersion => 0;

        public bool IsEditPending { get; set; }

        public List<string?[]> Begun { get; } = [];

        public int Ended { get; private set; }

        public void BeginUndoStep() => Begun.Add([.. lines.Select(line => line.Name)]);

        public void EndUndoStep() => Ended++;
    }

    private readonly ObservableCollection<Line> _lines = [new() { Name = "Flour" }, new() { Name = "Water" }];
    private readonly List<Line> _drafts = [];

    private Line NewDraft()
    {
        var draft = new Line();
        _drafts.Add(draft);
        return draft;
    }

    private IRenderedComponent<LineGrid<Line>> Render(BunitContext context, Action<ComponentParameterCollectionBuilder<LineGrid<Line>>>? more = null) =>
        context.Render<LineGrid<Line>>(parameters =>
        {
            parameters
                .Add(grid => grid.Items, _lines)
                .Add(grid => grid.NewItem, NewDraft)
                .Add(grid => grid.Header, "<th>Name</th>")
                .Add(grid => grid.Row, line => $"<td class=\"name\">{line.Name}</td>");
            more?.Invoke(parameters);
        });

    /// <summary>Each row's click handler, by the id the page knows it by: a different id is a handler swapped in.</summary>
    private static List<string?> ClickHandlers(IRenderedComponent<LineGrid<Line>> grid) =>
        [.. grid.FindAll("tbody tr").Select(row => row.GetAttribute("blazor:onclick"))];

    [Test]
    public async Task A_lines_handlers_are_kept_when_the_table_is_drawn_again()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        var before = ClickHandlers(grid);

        // Drawn again, as its screen draws it for any change it shows, with the lines as they were.
        grid.Render();

        before.Should().HaveCount(3).And.NotContainNulls().And.OnlyHaveUniqueItems();
        ClickHandlers(grid).Should().Equal(before);
    }

    [Test]
    public async Task A_line_taken_out_leaves_the_others_their_handlers()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);
        var before = ClickHandlers(grid);

        await grid.InvokeAsync(() => _lines.RemoveAt(0));
        grid.Render();

        grid.FindAll("td.name").Select(cell => cell.TextContent).Should().Equal("Water", "");
        ClickHandlers(grid).Should().Equal(before.Skip(1));
    }

    [Test]
    public async Task Rows_drawn_above_the_lines_are_no_lines_and_pick_none()
    {
        await using var context = AppServices.NewContext();
        Line? picked = null;
        var grid = Render(context, more => more
            .Add(g => g.Leading, "<tr class=\"line-fixed\"><td class=\"row-header\"></td><td class=\"done\">Sugar, received</td></tr>")
            .Add(g => g.SelectedItemChanged, line => picked = line));

        grid.FindAll("tbody tr").Select(row => row.ClassList.Contains("line-fixed")).Should().Equal(true, false, false, false);
        grid.Find("tr.line-fixed td.done").TextContent.Should().Be("Sugar, received");
        grid.FindAll("td.name").Select(cell => cell.TextContent).Should().Equal("Flour", "Water", "");
        var done = grid.Find("tr.line-fixed");
        (done.GetAttribute("blazor:onclick"), done.GetAttribute("blazor:onfocusin"))
            .Should().Be(((string?)null, (string?)null), "a click on a row above the lines doesn't pick a line");
        picked.Should().BeNull();
    }

    /// <summary>
    /// The table is marked typed-into, which base.css hides a row's arrows and empty ticks by, off the row in use: a table
    /// with only the lines' look (RMS's Prices from MMS, a list to tick) isn't, and shows its ticks (code review, 2026-12-17).
    /// </summary>
    [Test]
    public async Task Its_table_is_marked_typed_into_for_the_controls_shown_on_the_row_in_use()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context);

        grid.Find("table").ClassList.Should().Contain(["line-grid", "typed-into"]);
    }

    [Test]
    public async Task The_lines_are_followed_by_an_add_row()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context);

        var rows = grid.FindAll("tbody tr");
        rows.Should().HaveCount(3);
        rows.Select(row => row.ClassList.Contains("add-row")).Should().Equal(false, false, true);
        grid.FindAll("td.name").Select(cell => cell.TextContent).Should().Equal("Flour", "Water", "");
    }

    [Test]
    public async Task Typing_in_the_add_row_makes_it_a_line_and_a_new_add_row_takes_its_place()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context);

        await grid.InvokeAsync(() => _drafts[0].Name = "Yeast");

        await grid.WaitForAssertionAsync(() => _lines.Select(line => line.Name).Should().Equal("Flour", "Water", "Yeast"));
        _lines[2].Should().BeSameAs(_drafts[0]);
        _drafts.Should().HaveCount(2, "a fresh draft takes the add row");
        var rows = grid.FindAll("tbody tr");
        rows.Should().HaveCount(4);
        rows[^1].ClassList.Should().Contain("add-row");
    }

    [Test]
    public async Task A_table_with_blank_rows_has_that_many_add_rows_the_first_marked()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, parameters => parameters.Add(g => g.BlankRows, 3));

        grid.FindAll("tbody tr").Select(row => row.ClassList.Contains("add-row")).Should().Equal(false, false, true, true, true);
        grid.FindAll("tr.add-row td.row-header").Select(cell => cell.ChildElementCount > 0).Should().Equal(true, false, false);
        grid.FindAll("tr.add-row").Select(row => row.HasAttribute("inert")).Should().Equal(false, true, true);
        grid.FindAll("tr.next-input").Should().ContainSingle().Which.Should().BeSameAs(grid.FindAll("tr.add-row")[0]);
        _drafts.Should().HaveCount(3);
        _lines.Should().HaveCount(2, "add rows left alone are never lines");
    }

    /// <summary>
    /// Only the first add row takes typing, the ones under it drawn but closed (inert), so no row is passed by: a line typed
    /// lower down left blank lines above it, which Save leaves out, and Save's "Line 2" was then no longer the table's
    /// second row (code review, 2026-12-17). Typed into, the first becomes a line, and the next takes its turn.
    /// </summary>
    [Test]
    public async Task Only_the_first_add_row_takes_typing_so_no_row_is_passed_by()
    {
        await using var context = AppServices.NewContext();
        Line? picked = null;
        var grid = Render(context, parameters => parameters.Add(g => g.BlankRows, 3).Add(g => g.SelectedItemChanged, line => picked = line));
        var (first, second) = (_drafts[0], _drafts[1]);

        // One under the first changed all the same (by the screen): it stays a draft, and nothing joins the lines.
        await grid.InvokeAsync(() => second.Cost = 1m);
        grid.Render();
        _lines.Should().HaveCount(2);

        await grid.InvokeAsync(() => first.Name = "Yeast");

        await grid.WaitForAssertionAsync(() => _lines.Select(line => line.Name).Should().Equal("Flour", "Water", "Yeast"));
        picked.Should().BeSameAs(first);
        _drafts.Should().HaveCount(4, "a fresh draft keeps three add rows");
        var adding = grid.FindAll("tr.add-row");
        adding.Select(row => row.HasAttribute("inert")).Should().Equal(false, true, true);
        adding[0].ClassList.Should().Contain("next-input", "the row under the line just added takes its turn");
        grid.FindAll("tr.add-row td.row-header").Select(cell => cell.ChildElementCount > 0).Should().Equal(true, false, false);
    }

    /// <summary>
    /// The add row takes typing only once the last line lets it (OpensAddRow: a purchase order's line has its item first,
    /// as inFlow's): till then it's closed too, the line it waits on being where typing goes next.
    /// </summary>
    [Test]
    public async Task The_add_row_waits_for_the_line_above_it_to_open_it()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, parameters => parameters.Add(g => g.BlankRows, 2).Add(g => g.OpensAddRow, line => line.Name is not null));
        grid.FindAll("tr.add-row").Select(row => row.HasAttribute("inert")).Should().Equal([false, true], "the lines above have their names");

        // A cost typed first, the name not yet: it's a line, and the add row under it waits for its name.
        await grid.InvokeAsync(() => _drafts[0].Cost = 2m);
        await grid.WaitForAssertionAsync(() => _lines.Should().HaveCount(3));
        var waiting = _lines[2];

        grid.FindAll("tr.add-row").Select(row => row.HasAttribute("inert")).Should().Equal(true, true);
        grid.FindAll("tr.add-row td.row-header").Select(cell => cell.ChildElementCount > 0).Should().Equal([false, false], "no + while it can't be typed into");
        grid.FindAll("tbody tr")[2].ClassList.Should().Contain("next-input", "typing goes to the line still without its name");

        await grid.InvokeAsync(() => waiting.Name = "Yeast");
        grid.Render();

        grid.FindAll("tr.add-row").Select(row => row.HasAttribute("inert")).Should().Equal(false, true);
        grid.FindAll("tr.add-row")[0].ClassList.Should().Contain("next-input");
        grid.FindAll("tr.next-input").Should().ContainSingle();
    }

    [Test]
    public async Task Fewer_blank_rows_let_go_of_the_drafts_beyond_them()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, parameters => parameters.Add(g => g.BlankRows, 3));
        var dropped = _drafts[2];

        grid.Render(parameters => parameters.Add(g => g.BlankRows, 1));
        await grid.InvokeAsync(() => dropped.Name = "Yeast");

        grid.FindAll("tr.add-row").Should().ContainSingle();
        _lines.Should().HaveCount(2, "a draft let go is no longer watched");
    }

    [Test]
    public async Task An_add_row_left_alone_is_never_a_line()
    {
        await using var context = AppServices.NewContext();

        Render(context);

        _lines.Should().HaveCount(2);
        _drafts.Should().ContainSingle();
    }

    [Test]
    public async Task An_add_row_the_screen_changes_while_its_still_blank_stays_the_add_row()
    {
        await using var context = AppServices.NewContext();
        var grid = Render(context, parameters => parameters.Add(g => g.IsBlank, line => line.Name is null));

        // A composite's Products table prices its add row as costs arrive: nothing was typed, so it isn't a line.
        await grid.InvokeAsync(() => _drafts[0].Cost = 12.5m);

        _lines.Should().HaveCount(2);
        _drafts.Should().ContainSingle();

        await grid.InvokeAsync(() => _drafts[0].Name = "Yeast");

        await grid.WaitForAssertionAsync(() => _lines.Should().HaveCount(3));
    }

    [Test]
    public async Task A_read_only_table_has_no_add_row()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, parameters => parameters.Add(g => g.ReadOnly, true));

        grid.FindAll("tbody tr").Should().HaveCount(2);
        grid.FindAll("tr.add-row").Should().BeEmpty();
        grid.FindAll("tr.next-input").Should().BeEmpty("nothing is typed into it");
    }

    [Test]
    public async Task Clicking_a_line_picks_it_but_the_add_row_is_never_the_line_picked()
    {
        await using var context = AppServices.NewContext();
        Line? picked = null;
        var grid = Render(context, parameters => parameters.Add(g => g.SelectedItemChanged, line => picked = line));

        grid.FindAll("tbody tr")[1].Click();
        picked.Should().BeSameAs(_lines[1]);

        picked = null;
        grid.Find("tr.add-row").Click();
        picked.Should().BeNull("Remove takes lines only");
    }

    [Test]
    public async Task A_line_dropped_on_another_takes_its_place_as_one_undo_step_and_is_picked()
    {
        await using var context = AppServices.NewContext();
        _lines.Add(new() { Name = "Salt" });
        var form = new Form(_lines);
        Line? picked = null;
        var grid = Render(context, parameters => parameters
            .Add(g => g.Reorderable, true)
            .Add(g => g.SelectedItemChanged, line => picked = line)
            .AddCascadingValue<IUndoRecorder>(form));
        var flour = _lines[0];

        // Flour, the first line, dropped on Salt, the third: the page's watch says so by the places it drew them at.
        await grid.InvokeAsync(() => grid.Instance.MoveLine(0, 2));

        _lines.Select(line => line.Name).Should().Equal("Water", "Salt", "Flour");
        form.Begun.Should().ContainSingle().Which.Should().Equal("Flour", "Water", "Salt");
        form.Ended.Should().Be(1);
        picked.Should().BeSameAs(flour);
        grid.FindAll("td.name").Select(cell => cell.TextContent).Should().Equal("Water", "Salt", "Flour", "");
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(0, 2)]
    [Arguments(-1, 1)]
    [Arguments(1, 5)]
    public async Task A_drop_on_the_line_itself_or_where_no_line_is_moves_nothing(int from, int to)
    {
        await using var context = AppServices.NewContext();
        var form = new Form(_lines);
        var grid = Render(context, parameters => parameters.Add(g => g.Reorderable, true).AddCascadingValue<IUndoRecorder>(form));

        // Two lines: the third place is the add row's.
        await grid.InvokeAsync(() => grid.Instance.MoveLine(from, to));

        _lines.Select(line => line.Name).Should().Equal("Flour", "Water");
        form.Begun.Should().BeEmpty();
    }

    [Test]
    public async Task Only_the_lines_of_a_table_kept_in_order_are_dragged()
    {
        await using var context = AppServices.NewContext();

        var ordered = Render(context, parameters => parameters.Add(g => g.Reorderable, true));
        var unordered = Render(context);

        ordered.FindAll("tbody td.row-header").Select(cell => cell.GetAttribute("data-drag")).Should().Equal("true", "true", null);
        ordered.FindAll("[draggable]").Should().BeEmpty("the browser's own drag never drops in the window: the page's watch drags by the pointer");
        unordered.FindAll("td.row-header[data-drag]").Should().BeEmpty();
        context.JSInterop.Invocations.Count(i => i.Identifier == "tinapayan.watchLineDrag").Should().Be(2);

        await unordered.InvokeAsync(() => unordered.Instance.MoveLine(0, 1));
        _lines.Select(line => line.Name).Should().Equal("Flour", "Water");
    }

    /// <summary>
    /// A read-only table that keeps its add rows (ClosedRows: a purchase order's Receive and Return tabs before anything
    /// can come or go back) draws them all closed, with nothing marked to type into, and a draft the screen changes stays one.
    /// </summary>
    [Test]
    public async Task A_read_only_table_that_keeps_its_add_rows_draws_them_all_closed()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, parameters => parameters.Add(g => g.ReadOnly, true).Add(g => g.ClosedRows, true).Add(g => g.BlankRows, 3));

        grid.FindAll("tr.add-row").Select(row => row.HasAttribute("inert")).Should().Equal(true, true, true);
        grid.FindAll("tr.add-row td.row-header").Select(cell => cell.ChildElementCount > 0).Should().Equal([false, false, false], "no + where nothing is typed");
        grid.FindAll("tr.next-input").Should().BeEmpty();

        await grid.InvokeAsync(() => _drafts[0].Name = "Yeast");
        grid.Render();
        _lines.Should().HaveCount(2, "a table that takes no typing adds no line");
        grid.FindAll("tr.add-row").Should().HaveCount(3);
    }

    /// <summary>A table only to read (an item's Movement History) leaves the row header out, its heading and every row's.</summary>
    [Test]
    public async Task A_table_without_row_headers_draws_none_on_its_lines_add_rows_or_heading()
    {
        await using var context = AppServices.NewContext();

        var grid = Render(context, parameters => parameters.Add(g => g.ReadOnly, true).Add(g => g.ClosedRows, true).Add(g => g.BlankRows, 3).Add(g => g.RowHeaders, false));

        grid.FindAll(".row-header").Should().BeEmpty();
        grid.FindAll("tbody tr").Should().HaveCount(_lines.Count + 3, "the lines and the closed rows are drawn as before");
        grid.FindAll("tbody tr").Select(row => row.ChildElementCount).Distinct().Should().Equal([grid.Find("thead tr").ChildElementCount], "every row has the heading's cells, no more");
    }

    [Test]
    public async Task An_empty_read_only_table_is_blank()
    {
        await using var context = AppServices.NewContext();
        _lines.Clear();

        var grid = Render(context, parameters => parameters.Add(g => g.ReadOnly, true));

        grid.FindAll("tbody tr").Should().BeEmpty();
    }

    [Test]
    public async Task A_table_left_is_let_go_though_its_lines_and_draft_live_on()
    {
        await using var context = AppServices.NewContext();

        var left = context.ShowAndLeave<LineGrid<Line>>(
            parameters => parameters
                .Add(grid => grid.Items, _lines)
                .Add(grid => grid.NewItem, NewDraft)
                .Add(grid => grid.Header, "<th>Name</th>")
                .Add(grid => grid.Row, line => $"<td class=\"name\">{line.Name}</td>"),
            whileShown: grid => grid.FindAll("tbody tr").Should().HaveCount(3));

        // What the screen works out goes on changing once the table has gone: its lines' costs, and its draft's.
        await context.Renderer.Dispatcher.InvokeAsync(() =>
        {
            foreach (var line in _lines.Concat(_drafts))
            {
                line.Cost = 1m;
            }
        });

        left.IsCollected().Should().BeTrue("the screen's lines and draft outlive every visit to it, and must hold on to none of the tables drawn from them");
        GC.KeepAlive(_drafts);
    }
}
