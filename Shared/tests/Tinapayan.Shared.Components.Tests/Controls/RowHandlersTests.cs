using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// A table's cell handlers are made once for each row and cell and kept: the same callback each drawing, so Blazor takes a
/// cell's parameters as unchanged and leaves it alone, and the handler sets its own row's value.
/// </summary>
public class RowHandlersTests
{
    [Test]
    public void A_row_and_cell_get_the_same_callback_each_drawing_and_another_row_or_cell_its_own()
    {
        var handlers = new RowHandlers(new Receiver());
        Row first = new(), second = new();

        var name = handlers.Of(first, nameof(Row.Name), static (Row r, string v) => r.Name = v);

        handlers.Of(first, nameof(Row.Name), static (Row r, string v) => r.Name = v).Should().Be(name, "Blazor compares the receiver and the delegate");
        handlers.Of(second, nameof(Row.Name), static (Row r, string v) => r.Name = v).Should().NotBe(name);
        handlers.Of(first, nameof(Row.Note), static (Row r, string v) => r.Note = v).Should().NotBe(name);
    }

    [Test]
    public async Task A_callback_sets_its_own_rows_value_and_tells_the_receiver()
    {
        var receiver = new Receiver();
        var handlers = new RowHandlers(receiver);
        Row first = new(), second = new();

        await handlers.Of(second, nameof(Row.Name), static (Row r, string v) => r.Name = v).InvokeAsync("Breads");

        (first.Name, second.Name).Should().Be((null, "Breads"));
        receiver.Handled.Should().Be(1, "the component whose markup the cell is in is drawn again, as with a lambda");
    }

    [Test]
    public async Task A_handler_given_the_component_gets_it_and_is_the_same_callback_each_drawing()
    {
        var receiver = new Receiver();
        var handlers = new RowHandlers(receiver);
        Row row = new();

        var note = handlers.Of(row, nameof(Row.Note), static (Receiver r, Row line, string v) => line.Note = $"{v} {r.Handled}");

        handlers.Of(row, nameof(Row.Note), static (Receiver r, Row line, string v) => line.Note = $"{v} {r.Handled}").Should().Be(note);
        await note.InvokeAsync("Tick");
        row.Note.Should().Be("Tick 1", "the handler is given the component the cell is drawn in");
    }

    // A Settings table's rows live as long as the window, its page as long as a visit: the handlers kept with a row
    // reached the page, and so this table, and each visit kept its page for good (the window's soak run, 2026-12-04).
    [Test]
    public void The_handlers_kept_with_a_row_let_go_of_the_component_that_drew_it()
    {
        Row row = new();

        var left = DrawAndLeave(row);

        left.IsCollected().Should().BeTrue("a row outlives the component that draws its cells, and must not keep it");
        GC.KeepAlive(row);
    }

    // Kept out of the test, so nothing of the test's keeps the component alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference DrawAndLeave(Row row)
    {
        var receiver = new Receiver();
        var handlers = new RowHandlers(receiver);
        handlers.Of(row, nameof(Row.Name), static (Row r, string v) => r.Name = v);
        handlers.Of(row, "Arrive", static (Row r) => r.Note = "arrived");
        handlers.Of(row, "Leave", static (Row r) => Task.CompletedTask);
        handlers.Of(row, nameof(Row.Note), static (Receiver c, Row r, string v) => r.Note = v);
        return new WeakReference(receiver);
    }

    private sealed class Row
    {
        public string? Name { get; set; }

        public string? Note { get; set; }
    }

    private sealed class Receiver : IHandleEvent
    {
        public int Handled { get; private set; }

        public Task HandleEventAsync(EventCallbackWorkItem item, object? arg)
        {
            Handled++;
            return item.InvokeAsync(arg);
        }
    }
}
