using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>
/// A record view's form, as its tab shows it: the record it holds (0 for a new one not saved yet), the name on the tab, and
/// whether it holds unsaved changes. The form tells of a change to any of them through PropertyChanged.
/// </summary>
public interface ITabForm : IUnsavedChangesScreen, INotifyPropertyChanged
{
    /// <summary>The saved record the form shows, by its id; 0 for a new one not saved yet.</summary>
    int RecordId { get; }

    /// <summary>The name on the tab: the record's as saved, or "New sub-recipe" for a new one.</summary>
    string TabTitle { get; }

    /// <summary>
    /// The view's list has saved the records <paramref name="ids"/> itself (a rename, a move), before the view loads: the
    /// form takes its record's new saved time at that load if it's one of them, keeping what's typed.
    /// </summary>
    void FollowOwnSaveOf(IEnumerable<int> ids);
}

/// <summary>
/// A view's open forms, whichever of them shows, and whether or not the view does: what the window asks about as it
/// closes (UnsavedChangesGuard), and what its leave warning follows.
/// </summary>
public interface IOpenForms
{
    IReadOnlyList<IUnsavedChangesScreen> OpenForms { get; }
}

/// <summary>
/// One tab of a record view (<see cref="RecordTabs{TForm}"/>): a form, holding a record or a new one, and whether it's the
/// view's preview tab, which the next record opened from the list replaces, as Visual Studio Code's preview editor is.
/// </summary>
public sealed class RecordTab<TForm> : ObservableState
    where TForm : class, ITabForm
{
    internal RecordTab(TForm form, int number, bool isPreview)
    {
        Form = form;
        Number = number;
        _isPreview = isPreview;
    }

    public TForm Form { get; }

    /// <summary>
    /// The tab's own number, unique in its view: a new record's address carries it (sub-recipes/new/3), and it stays the
    /// tab's once the record is saved, so going back to that address finds the tab.
    /// </summary>
    public int Number { get; }

    /// <summary>
    /// The saved record the tab shows or is opening, by its id; 0 for a new one. A form that says which record it holds only
    /// once it's read would otherwise be taken for the one before meanwhile: a double-click opened the record in two tabs, and
    /// Back put the address of the one it had left in the place of the one it came to.
    /// </summary>
    public int RecordId => _opening ?? Form.RecordId;

    /// <summary>The record its form was given to read (<see cref="Open"/>), until the form says it holds one.</summary>
    private int? _opening;

    /// <summary>Has the form open the saved record <paramref name="recordId"/> (0 for none) with <paramref name="load"/>.</summary>
    internal void Open(int recordId, Action<TForm> load)
    {
        _opening = recordId > 0 ? recordId : null;
        load(Form);
        if (Form.RecordId == recordId)
        {
            _opening = null;
        }
    }

    /// <summary>Whether its form is still reading the record it was given.</summary>
    public bool IsOpening => _opening is not null;

    /// <summary>The form holds a record now, or a new one, or couldn't read it: what it says is what the tab shows.</summary>
    internal void Opened() => _opening = null;

    private bool _isPreview;
    /// <summary>
    /// Whether this is the view's preview tab: the next record opened from the list takes its place while its form holds
    /// nothing unsaved. A double-click keeps it, as an edit does (RecordViewState).
    /// </summary>
    public bool IsPreview
    {
        get => _isPreview;
        internal set => RaiseAndSetIfChanged(ref _isPreview, value);
    }
}

/// <summary>
/// A record view's tabs, in their order along its strip, and the one showing (<see cref="Active"/>). Each holds a form of
/// its own, so each record keeps its edits, and its undo, while another shows. At most one is the preview tab. The view
/// opens, keeps and closes them (RecordViewState); <see cref="Changed"/> says whatever the strip draws has changed.
/// </summary>
public sealed class RecordTabs<TForm> : ObservableState
    where TForm : class, ITabForm
{
    private readonly ObservableCollection<RecordTab<TForm>> _all = [];
    private int _lastNumber;

    public RecordTabs()
    {
        All = new ReadOnlyObservableCollection<RecordTab<TForm>>(_all);
    }

    /// <summary>The tabs, in their order along the strip.</summary>
    public ReadOnlyObservableCollection<RecordTab<TForm>> All { get; }

    private RecordTab<TForm>? _active;
    /// <summary>The tab showing; null while none is open.</summary>
    public RecordTab<TForm>? Active
    {
        get => _active;
        private set => RaiseAndSetIfChanged(ref _active, value);
    }

    /// <summary>The preview tab, if there is one.</summary>
    public RecordTab<TForm>? Preview => _all.FirstOrDefault(tab => tab.IsPreview);

    /// <summary>
    /// Raised when anything the strip draws changes: a tab opened, closed, shown or kept, or a form's title, record or unsaved
    /// changes. As a record is deleted too (<see cref="IsDeleted"/>).
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Raised as the record showing is about to give its form to another (<see cref="RecordViewState{TForm, TCheck}.OpensInPlace"/>): a
    /// new one just saved goes to its own address before that, to come back to.
    /// </summary>
    public event Action? GivingWay;

    internal void GiveWay() => GivingWay?.Invoke();

    /// <summary>The tab holding the saved record <paramref name="recordId"/>, or opening it; null for none, or for 0.</summary>
    public RecordTab<TForm>? Holding(int recordId) => recordId > 0 ? _all.FirstOrDefault(tab => tab.RecordId == recordId) : null;

    // Replaced whole, as it's read on other threads.
    private ImmutableHashSet<int> _deleted = [];

    /// <summary>Whether the record <paramref name="recordId"/> was deleted from this view: its address is none to go back to.</summary>
    public bool IsDeleted(int recordId) => _deleted.Contains(recordId);

    internal void MarkDeleted(int recordId)
    {
        _deleted = _deleted.Add(recordId);
        Changed?.Invoke();
    }

    /// <summary>The tab numbered <paramref name="number"/> (<see cref="RecordTab{TForm}.Number"/>), if it's still open.</summary>
    public RecordTab<TForm>? Numbered(int number) => _all.FirstOrDefault(tab => tab.Number == number);

    /// <summary>A tab for <paramref name="form"/>, after the one showing (or last, with none), not shown yet.</summary>
    internal RecordTab<TForm> Add(TForm form, bool isPreview)
    {
        var tab = new RecordTab<TForm>(form, ++_lastNumber, isPreview);
        _all.Insert(Active is { } active ? _all.IndexOf(active) + 1 : _all.Count, tab);
        tab.PropertyChanged += OnTabChanged;
        form.PropertyChanged += OnFormChanged;
        Changed?.Invoke();
        return tab;
    }

    /// <summary>Shows <paramref name="tab"/>, or none.</summary>
    internal void Activate(RecordTab<TForm>? tab)
    {
        if (tab != Active)
        {
            Active = tab;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// The form of <paramref name="tab"/> is done reading. One that couldn't read its record, or found it gone, holds what it
    /// did before, so the tab no longer claims the record: picked again, it's read again. False when it did hold it.
    /// </summary>
    internal bool EndOpening(RecordTab<TForm> tab)
    {
        if (!tab.IsOpening)
        {
            return false;
        }

        tab.Opened();
        Changed?.Invoke();
        return true;
    }

    /// <summary>Takes <paramref name="tab"/> off the strip. The one showing gives way to the tab before it, or else the one after.</summary>
    internal void Remove(RecordTab<TForm> tab)
    {
        var at = _all.IndexOf(tab);
        if (at < 0)
        {
            return;
        }

        tab.PropertyChanged -= OnTabChanged;
        tab.Form.PropertyChanged -= OnFormChanged;
        _all.RemoveAt(at);
        if (tab == Active)
        {
            Active = _all.Count == 0 ? null : _all[Math.Max(at - 1, 0)];
        }

        Changed?.Invoke();
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e) => Changed?.Invoke();

    private void OnFormChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ITabForm.RecordId))
        {
            _all.FirstOrDefault(tab => tab.Form == sender)?.Opened();
        }

        if (e.PropertyName is nameof(ITabForm.TabTitle) or nameof(ITabForm.RecordId) or nameof(IUnsavedChangesScreen.HasUnsavedChanges))
        {
            Changed?.Invoke();
        }
    }
}
