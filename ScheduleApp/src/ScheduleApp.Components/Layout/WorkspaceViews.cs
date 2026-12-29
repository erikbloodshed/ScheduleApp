using System.ComponentModel;
using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.Presentation.Employees;

namespace ScheduleApp.Components.Layout;

/// <summary>A record open in a view, as the window's tab that has it shows it.</summary>
/// <param name="Key">What tells it from the others for as long as it's open.</param>
/// <param name="Name">Its number or name, which its tab's tooltip has.</param>
/// <param name="Address">Its address.</param>
/// <param name="IsKept">Whether its view opened it to be kept, for a tab of its own.</param>
/// <param name="Form">Its form, which may hold unsaved changes.</param>
/// <param name="IsBlank">Whether it's a new record with nothing typed.</param>
/// <param name="Activate">Makes it the one its view shows; given a saved record's id, the one its view opens that in.</param>
/// <param name="Release">Lets go of it, asking nothing.</param>
public sealed record WorkspaceRecord(object Key, string Name, string Address, bool IsKept, IUnsavedChangesScreen Form, bool IsBlank, Action<int?> Activate, Action Release);

/// <summary>
/// What the window's tabs (<see cref="WorkspaceState"/>) ask of a screen whose forms can hold unsaved changes. The screen's
/// state owns the forms: their edits, undo and saving are its own.
/// </summary>
public interface IWorkspaceView
{
    /// <summary>The screen's address, as the Menu has it (<see cref="AppMenu"/>).</summary>
    string Address { get; }

    /// <summary>The records open in it.</summary>
    IReadOnlyList<WorkspaceRecord> Records { get; }

    /// <summary>The form of a screen that opens no records in tabs; null for one that does.</summary>
    IUnsavedChangesScreen? Form { get; }

    /// <summary>Whether its record <paramref name="id"/> was deleted here: its address is none to go back to.</summary>
    bool IsDeleted(int id);

    /// <summary>
    /// Shows a new record for a tab that comes to it, one no other tab has (<paramref name="isTaken"/>, by its key), and returns its key;
    /// null for a screen that opens none.
    /// </summary>
    object? ShowBlank(Func<object, bool> isTaken);

    /// <summary>What it asks before it keeps a record in a tab of its own; one that opens no records asks nothing.</summary>
    Func<bool>? MayAddTab { set; }

    /// <summary>Raised when anything its tabs show has changed, on whichever thread changed it.</summary>
    event Action? Changed;
}

/// <summary>Employees': one form beside its list, and one tab.</summary>
public sealed class EmployeesWorkspaceView : IWorkspaceView, IDisposable
{
    private readonly EmployeesState _state;

    public EmployeesWorkspaceView(EmployeesState state)
    {
        _state = state;
        state.PropertyChanged += OnStateChanged;
    }

    public string Address => "employees";

    public IReadOnlyList<WorkspaceRecord> Records => [];

    public IUnsavedChangesScreen Form => _state;

    // Its address goes back to the list's as the one deleted leaves the form.
    public bool IsDeleted(int id) => false;

    public object? ShowBlank(Func<object, bool> isTaken) => null;

    public Func<bool>? MayAddTab
    {
        set { }
    }

    public event Action? Changed;

    private void OnStateChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();

    public void Dispose() => _state.PropertyChanged -= OnStateChanged;
}
