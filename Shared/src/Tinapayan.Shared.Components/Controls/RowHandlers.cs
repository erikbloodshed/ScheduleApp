using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// The handlers of a table's cells (a <see cref="LineGrid{TRow}"/>'s fields), each made once for its row and cell and kept
/// with the row, as LineGrid's and FolderTree's RowEvents are. A lambda over the row in the markup is a new callback on
/// every drawing, so every cell of every row took new parameters, and was drawn again, each time anything on the screen
/// changed. Blazor takes a callback with the same receiver and delegate as unchanged (its ChangeDetection counts an
/// EventCallback immutable, and compares the two), so a cell given the one it had is left alone when the table is drawn
/// for something else.
/// </summary>
/// <remarks>
/// What's kept with a row is its handlers' delegates alone, never the component: a row can outlive the component that
/// draws it (a Settings table's rows live as long as the window, its page only as long as a visit), and the table keeps a
/// row's value alive for as long as the row is. A value that reached the component reached this table too, so neither
/// was ever let go, and each visit to a Settings table kept its page (the window's soak run, 2026-12-04). So a handler is
/// a static lambda, over nothing but the row and the value it's given; one that needs the component is given it, held
/// weakly (<see cref="Of{TReceiver,TRow,T}"/>). The callback is put together with the receiver as it's asked for.
/// </remarks>
/// <param name="receiver">The component whose markup the cells are in, drawn again after a handler runs, as it was for its lambdas.</param>
public sealed class RowHandlers(IHandleEvent receiver)
{
    // Keyed by the row, weakly: a row that's gone takes its handlers with it, and nothing here keeps it. The values reach
    // the row and the handler, never the receiver (above).
    private readonly ConditionalWeakTable<object, Dictionary<string, MulticastDelegate>> _made = [];

    // The receiver as a handler that needs it reaches it: weakly, so the handlers kept with a row never keep it.
    private readonly WeakReference<IHandleEvent> _receiver = new(receiver);

    /// <summary>
    /// The callback that runs <paramref name="handle"/> on <paramref name="row"/> for its <paramref name="cell"/>, made the
    /// first time it's asked for. <paramref name="handle"/> is a static lambda over the row it's given (no closure, so
    /// nothing is made on a drawing, and nothing of the component's is kept with the row); <paramref name="cell"/> names
    /// the cell, the property it sets.
    /// </summary>
    public EventCallback<T> Of<TRow, T>(TRow row, string cell, Action<TRow, T> handle)
        where TRow : class
        => new(receiver, Made(row, cell, handle, static (r, h) => (Action<T>)(value => h(r, value))));

    /// <summary>
    /// The same, for a handler that needs the component, given it as <typeparamref name="TReceiver"/> (the undo step a
    /// tick makes): still a static lambda, so the component isn't kept with the row.
    /// </summary>
    public EventCallback<T> Of<TReceiver, TRow, T>(TRow row, string cell, Action<TReceiver, TRow, T> handle)
        where TReceiver : class, IHandleEvent
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var handler))
        {
            handler = Bind(_receiver, row, handle);
            made[cell] = handler;
        }

        return new(receiver, handler);

        // Out of the method, so its closure is made only the first time, not on every drawing.
        static Action<T> Bind(WeakReference<IHandleEvent> self, TRow row, Action<TReceiver, TRow, T> handle) => value =>
        {
            // A cell's event reaches only a component that's shown, so it's there.
            if (self.TryGetTarget(out var shown))
            {
                handle((TReceiver)shown, row, value);
            }
        };
    }

    /// <summary>The same, for a handler that needs the component and has work to await (an item added from a line's picker).</summary>
    public EventCallback<T> OfAsync<TReceiver, TRow, T>(TRow row, string cell, Func<TReceiver, TRow, T, Task> handle)
        where TReceiver : class, IHandleEvent
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var handler))
        {
            handler = Bind(_receiver, row, handle);
            made[cell] = handler;
        }

        return new(receiver, handler);

        static Func<T, Task> Bind(WeakReference<IHandleEvent> self, TRow row, Func<TReceiver, TRow, T, Task> handle) => value =>
            self.TryGetTarget(out var shown) ? handle((TReceiver)shown, row, value) : Task.CompletedTask;
    }

    /// <summary>
    /// The callback that runs <paramref name="handle"/> on <paramref name="row"/> for its <paramref name="cell"/>'s event that
    /// carries nothing (the cell took the cursor), made the first time it's asked for, as <see cref="Of{TRow,T}"/>.
    /// </summary>
    public EventCallback Of<TRow>(TRow row, string cell, Action<TRow> handle)
        where TRow : class
        => new(receiver, Made(row, cell, handle, static (r, h) => (Action)(() => h(r))));

    /// <summary>The same, for a handler with work to await (the cell was left, and what was typed is settled).</summary>
    public EventCallback Of<TRow>(TRow row, string cell, Func<TRow, Task> handle)
        where TRow : class
        => new(receiver, Made(row, cell, handle, static (r, h) => (Func<Task>)(() => h(r))));

    // The row's delegate for the cell, made by make the first time; make is static, so asking makes nothing.
    private MulticastDelegate Made<TRow, THandle>(TRow row, string cell, THandle handle, Func<TRow, THandle, MulticastDelegate> make)
        where TRow : class
    {
        var made = _made.GetOrCreateValue(row);
        if (!made.TryGetValue(cell, out var handler))
        {
            handler = make(row, handle);
            made[cell] = handler;
        }

        return handler;
    }
}
