using System.Reactive.Disposables;
using Tinapayan.Shared.Presentation.Trees;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>
/// A record view: its list beside a strip of tabs, each holding a form of its own
/// (<see cref="Tabs"/>), as Visual Studio Code's editors are, so each record keeps its edits and its undo while another
/// shows, and a record shows in one tab at most. A record picked in the list opens in the preview tab, which the next pick
/// replaces while it holds nothing unsaved; one with changes, or kept by a double-click, stays. The view's own work (its
/// load, the list's actions) runs as the form showing does (<see cref="Runner"/>), so what it says shows on that form; and a
/// form's question asked while no page shows it goes to the view's own page (<see cref="AddTab"/>).
/// <para>
/// What the view's list and Vim keys ask of it is the form showing's, passed on here for every view: its part host
/// (IScreenPartHost, IFormPartHost), its undo (IUndoRecorder), its Save and Delete (IRecordScreen), and what the list's
/// actions need of the forms (IRecordListHost). Each view adds its lists, its load and its own actions.
/// </para>
/// </summary>
/// <typeparam name="TForm">The view's form: one record's, a new one's, or a copy's.</typeparam>
/// <typeparam name="TCheck">What a rename or a move from the list sends with its write, as the app's repositories take it.</typeparam>
public abstract class RecordViewState<TForm, TCheck> : ScreenState, IOpenForms, IRecordScreen, IRecordView<TForm>, IRecordListHost<TCheck>, IDisposable
    where TForm : ScreenState, ITabForm, IDisposable
    where TCheck : class
{
    /// <summary>What ties each tab's form to the view, let go of as the tab closes.</summary>
    private readonly Dictionary<RecordTab<TForm>, IDisposable> _wiring = [];

    /// <summary>What Save and Delete are while no tab is open (the Vim keys' <c>:w</c> and <c>:delete</c>): nothing to do.</summary>
    protected ScreenCommand NothingToDo { get; } = ScreenCommand.Of(() => { }, () => false);

    protected RecordViewState(ILogger logger)
        : base(logger)
    {
        // The list's row follows the tab showing, and a new record's row being named in the list goes with its tab.
        Tabs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RecordTabs<>.Active))
            {
                ViewList?.EndNewRow();

                // Not while the tab's form is still reading its record: it holds none yet, and picking no row for it, in the
                // middle of the click that picked the record's, threw. It follows as the form is done (FormShowsAnother,
                // EndOpeningAsync).
                if (Tabs.Active is not { IsOpening: true })
                {
                    ViewList?.SyncTreeSelection();
                }

                RaisePropertyChanged(nameof(Form));
            }
        };
    }

    /// <summary>The view's tabs, and the one showing.</summary>
    public RecordTabs<TForm> Tabs { get; } = new();

    /// <summary>The form of the tab showing; null while no tab is open, which is never in a view with a <see cref="StartBlank"/>.</summary>
    public TForm? Form => Tabs.Active?.Form;

    /// <summary>Reads the view's lists again and merges them into the list and every open form: as the view shows, and after a save.</summary>
    public abstract ScreenCommand LoadCommand { get; }

    /// <summary>New, from a form's header, the list or the Vim keys' <c>:new</c>: a new record in the preview tab.</summary>
    public abstract ScreenCommand NewCommand { get; }

    /// <summary>The Vim command line's <c>:e name</c>: opens the record the name means best, as an address would.</summary>
    public abstract bool OpenByName(string text);

    /// <summary>
    /// IRecordOpener: the record in the view's address (Back, Forward, a link from another screen, Find), shown as a pick in
    /// the list shows it. A list that doesn't hold it yet opens it at the end of the next load (<see cref="RecordToOpen"/>).
    /// </summary>
    public abstract void OpenRecord(int id);

    /// <summary>IRecordOpener: the record in the address the view opens on, at the end of its load, the list fresh only then.</summary>
    public virtual void OpenRecordOnLoad(int id) => RecordToOpen = id;

    /// <summary>An address is waiting for the view's load to open its record: what the view's address says meanwhile stays.</summary>
    public virtual bool IsOpeningRecord => RecordToOpen is not null;

    /// <summary>A record an address asked for before the list held it: the end of the next load opens it (<see cref="OpenRecordWaiting"/>).</summary>
    protected int? RecordToOpen { get; set; }

    /// <summary>
    /// The screen the view's own work runs as: the form showing, so what it says (a load that failed, a rename refused) shows
    /// where the user is looking, and its work counts with that form's; the view itself while no tab is open.
    /// </summary>
    protected ScreenState Runner => (ScreenState?)Form ?? this;

    /// <summary>The view's list, whose row follows the tab showing; none for a view without one.</summary>
    protected virtual RecordList? ViewList => null;

    /// <summary>A form for a new tab, tied to the view, holding nothing yet: a blank new record.</summary>
    protected abstract TForm NewForm();

    /// <summary>
    /// How the view starts the new record it shows while nothing is open in it, as New does, in a view that shows one
    /// (docs/adr/0017-a-new-form-while-nothing-is-open.md); null in one that shows none.
    /// </summary>
    protected virtual Action<TForm>? StartBlank => null;

    /// <summary>
    /// Whether <paramref name="tab"/> is what the view shows while nothing is open in it (<see cref="StartBlank"/>): its only tab,
    /// a new record with nothing typed. There's nothing in it to close.
    /// </summary>
    public bool IsBlank(RecordTab<TForm> tab)
    {
        ArgumentNullException.ThrowIfNull(tab);
        return StartBlank is not null && Tabs.All is [var only] && only == tab && tab.RecordId == 0 && !tab.Form.HasUnsavedChanges;
    }

    /// <summary>The tab that is what the view shows while nothing is open (<see cref="IsBlank"/>), kept or not; null while something is.</summary>
    private RecordTab<TForm>? BlankTab => Tabs.All is [var only] && IsBlank(only) ? only : null;

    /// <summary>Whether a tab's ✕ has something to close: any but <see cref="IsBlank"/>.</summary>
    public bool CanClose(RecordTab<TForm> tab) => !IsBlank(tab);

    /// <summary>With no tab open, shows a new record in the preview tab (<see cref="StartBlank"/>): as the view is made, and once its last tab has closed.</summary>
    protected void OpenBlank()
    {
        if (StartBlank is { } start && Tabs.All.Count == 0)
        {
            var tab = AddTab(isPreview: true);
            tab.Open(0, start);
            Tabs.Activate(tab);
        }
    }

    /// <summary>
    /// Whether what's picked in the list, New and a copy take the place of what shows, asking first about its unsaved changes, as in
    /// a window whose tabs are its own and not the view's: a tab is then added only by the window
    /// (<see cref="ShowBlank"/>) or for a record kept open. False where they open in the view's preview tab.
    /// </summary>
    public bool OpensInPlace { get; set; }

    /// <summary>Asked before a record is kept in a tab of its own, where the window has a most; it says so itself when there's no room.</summary>
    public Func<bool>? MayAddTab { get; set; }

    /// <summary>
    /// Shows a new record, untouched, for a tab of the window's that comes to the view: one that no other has
    /// (<paramref name="isTaken"/>), or else another.
    /// </summary>
    public RecordTab<TForm> ShowBlank(Func<RecordTab<TForm>, bool> isTaken)
    {
        var tab = Tabs.All.FirstOrDefault(tab => tab is { RecordId: 0, Form.HasUnsavedChanges: false } && !isTaken(tab));
        if (tab is null)
        {
            tab = AddTab(isPreview: true);
            if (StartBlank is { } start)
            {
                tab.Open(0, start);
            }
        }

        Show(tab);
        return tab;
    }

    /// <summary>Lets go of <paramref name="tab"/>, asking nothing: the window's tab that had it has closed, or shows another screen.</summary>
    public void Release(RecordTab<TForm> tab)
    {
        if (!Tabs.All.Contains(tab))
        {
            return;
        }

        // What the address asked for was for it: opened at the load's end, it would be in a tab none of the window's has.
        if (tab == Tabs.Active)
        {
            StopOpeningRecord();
        }

        Drop(tab);
    }

    /// <summary>What else ties <paramref name="form"/> to the view (its requests to other screens), let go of as its tab closes.</summary>
    protected virtual IDisposable Wire(TForm form) => Disposable.Empty;

    /// <summary>A tab with a new form, after the one showing, not shown yet.</summary>
    protected RecordTab<TForm> AddTab(bool isPreview)
    {
        var form = NewForm();
        var tab = Tabs.Add(form, isPreview);

        // Asked after the form's own page, which answers while it shows the form: a question the form asks while it isn't
        // showing (its tab closed with changes not saved) goes to the view's page, which shows the list beside it.
        _wiring[tab] = new CompositeDisposable(
            form.ConfirmDelete.RegisterHandler(async question => question.SetOutput(await ConfirmDelete.Handle(question.Input))),
            form.ConfirmUnsavedChanges.RegisterHandler(async question => question.SetOutput(await ConfirmUnsavedChanges.Handle(question.Input))),
            Wire(form));
        return tab;
    }

    /// <summary>
    /// The tab to open a record in that has no tab of its own: the blank one that shows while nothing is open, even kept by a
    /// double-click, or the preview tab while it holds nothing unsaved, else (keeping that one, now it holds changes) a new
    /// preview tab.
    /// </summary>
    private RecordTab<TForm> PreviewSlot()
    {
        if (BlankTab is { } blank)
        {
            blank.IsPreview = true;
            return blank;
        }

        if (Tabs.Preview is { } preview)
        {
            if (!preview.Form.HasUnsavedChanges)
            {
                return preview;
            }

            preview.IsPreview = false;
        }

        return AddTab(isPreview: true);
    }

    /// <summary>
    /// Shows the saved record <paramref name="recordId"/>: its own tab, if it has one (kept, with <paramref name="keep"/>), or
    /// else the preview slot (<see cref="PreviewSlot"/>), or a kept tab of its own with <paramref name="keep"/>, which
    /// <paramref name="load"/> fills. Returns the form that shows it. A record still
    /// waiting for a load to open it no longer is: this one is the later word. But for a view's first tab, a kept one its load
    /// opens on the way (a table kept from the last time), which the record it was asked for follows. Null when it isn't open yet: the
    /// form it takes the place of (<see cref="OpensInPlace"/>) is asked about first, or there's no room (<see cref="MayAddTab"/>).
    /// </summary>
    protected TForm? OpenInTab(int recordId, bool keep, Action<TForm> load)
    {
        var isOpenedByLoad = keep && Tabs.All.Count == 0 && LoadCommand.IsRunning;
        if (!isOpenedByLoad)
        {
            StopOpeningRecord();
        }

        if (Tabs.Holding(recordId) is { } open)
        {
            if (keep)
            {
                open.IsPreview = false;
            }

            Tabs.Activate(open);
            return open.Form;
        }

        if (OpensInPlace && !keep && Form is { HasUnsavedChanges: true } showing)
        {
            _ = OpenOnceAskedAsync(showing, () => OpenInTab(recordId, keep, load));
            return null;
        }

        if (keep && MayAddTab?.Invoke() == false)
        {
            return null;
        }

        // One kept takes the place of the blank record that shows while nothing is open, as a pick does; not in a window whose tabs
        // are its own, one of which may have it.
        var tab = !keep ? Slot() : (OpensInPlace ? null : BlankTab) ?? AddTab(isPreview: false);
        tab.Open(recordId, load);
        if (keep)
        {
            tab.IsPreview = false;
        }

        Tabs.Activate(tab);
        if (tab.IsOpening)
        {
            _ = EndOpeningAsync(tab);
        }

        return tab.Form;
    }

    // Not in the middle of the click that picked the row: the list goes back to the record showing once it's done, then the form is asked.
    private Task OpenOnceAskedAsync(TForm showing, Action open) => ((IScreenPartHost)this).Work.RunAsync(async () =>
    {
        try
        {
            await Task.Yield();
            ViewList?.SyncTreeSelection();
            if (await MayGiveWayAsync(showing))
            {
                open();
            }
        }
        catch (Exception ex)
        {
            ShowFailure(ex);
        }
    });

    // Its unsaved changes are saved or thrown away first.
    private async Task<bool> MayGiveWayAsync(TForm showing)
    {
        if (!await showing.ResolveUnsavedChangesAsync(revert: true) || showing != Form)
        {
            return false;
        }

        Tabs.GiveWay();
        return true;
    }

    /// <summary>The tab what's opened next goes in: the one showing (<see cref="OpensInPlace"/>), or the preview's.</summary>
    private RecordTab<TForm> Slot() => OpensInPlace && Tabs.Active is { } showing ? showing : PreviewSlot();

    /// <summary>
    /// Runs <paramref name="then"/>, which starts a new record: at once where it takes a tab of its own, or, where it takes the place
    /// of what shows (<see cref="OpensInPlace"/>), once its unsaved changes are saved or thrown away.
    /// </summary>
    protected async Task AfterUnsavedChangesAsync(Action then)
    {
        if (!OpensInPlace || Form is not { } showing || await MayGiveWayAsync(showing))
        {
            then();
        }
    }

    private async Task EndOpeningAsync(RecordTab<TForm> tab)
    {
        await tab.Form.WhenIdleAsync();
        if (Tabs.EndOpening(tab) && tab == Tabs.Active)
        {
            ViewList?.SyncTreeSelection();
        }
    }

    /// <summary>
    /// New, or a copy: a fresh form in the preview tab (or the one showing, <see cref="OpensInPlace"/>, asked about already:
    /// <see cref="AfterUnsavedChangesAsync"/>), which <paramref name="start"/> fills, and shown. A record still
    /// waiting for the load to open it no longer is: New is the later word.
    /// </summary>
    protected void OpenDraft(Action<TForm> start)
    {
        RecordToOpen = null;
        var tab = Slot();
        tab.Open(0, start);
        Show(tab);
    }

    /// <summary>
    /// The record an address asked for before the list held it, at the end of the load: the list holds it now, or never will
    /// (deleted, or never there), and it's no longer waited for: the address would follow no tab meanwhile
    /// (<see cref="IsOpeningRecord"/>, raised here for the page). Unless another load is running beside this one, which may have
    /// read the list before the record was added: then the last of them says, or, if that one fails, what this one found stands.
    /// </summary>
    protected void OpenRecordWaiting()
    {
        if (RecordToOpen is not { } id)
        {
            return;
        }

        OpenRecord(id);
        if (IsOpeningRecord && LoadCommand.Runs > 1)
        {
            _notFound = id;
            LoadCommand.CanExecuteChanged -= GiveUpNotFound;
            LoadCommand.CanExecuteChanged += GiveUpNotFound;
            return;
        }

        RecordToOpen = null;
        RaisePropertyChanged(nameof(IsOpeningRecord));
    }

    /// <summary>The record a load didn't find while another ran beside it, given up as the last of them ends.</summary>
    private int? _notFound;

    private void GiveUpNotFound(object? sender, EventArgs e)
    {
        if (LoadCommand.IsRunning)
        {
            return;
        }

        LoadCommand.CanExecuteChanged -= GiveUpNotFound;
        if (RecordToOpen == _notFound)
        {
            StopOpeningRecord();
        }
    }

    /// <summary>
    /// A record still waiting for a load to open it no longer is: another was picked, or the address names none. Raised for the
    /// page (<see cref="IsOpeningRecord"/>), as the tab picked may be the one showing already, which changes nothing else.
    /// </summary>
    public void StopOpeningRecord()
    {
        if (RecordToOpen is not null)
        {
            RecordToOpen = null;
            RaisePropertyChanged(nameof(IsOpeningRecord));
        }
    }

    /// <summary>Shows <paramref name="tab"/>: a click on it, its address (Back, Forward), or another tab closed.</summary>
    public void Show(RecordTab<TForm> tab)
    {
        StopOpeningRecord();
        Tabs.Activate(tab);
    }

    /// <summary>Keeps <paramref name="tab"/> open: a double-click on it, or on its record in the list. It's no longer the preview tab.</summary>
    public void Keep(RecordTab<TForm> tab) => tab.IsPreview = false;

    /// <summary>Shows the tab numbered <paramref name="number"/>, the one a new record's address names (sub-recipes/new/3), if it's still open.</summary>
    public void ShowNumbered(int number)
    {
        if (Tabs.Numbered(number) is { } tab)
        {
            Tabs.Activate(tab);
        }
    }

    /// <summary>
    /// Closes <paramref name="tab"/> (its ✕), once its form's unsaved changes are saved or thrown away: it's shown first, so
    /// the question is asked of the form in view. False when Cancel keeps it, or a Save refused does.
    /// </summary>
    public async Task<bool> CloseTabAsync(RecordTab<TForm> tab)
    {
        if (!Tabs.All.Contains(tab))
        {
            return true;
        }

        if (tab.Form.HasUnsavedChanges)
        {
            Tabs.Activate(tab);
            if (!await tab.Form.ResolveUnsavedChangesAsync(revert: false))
            {
                return false;
            }
        }

        Drop(tab);
        return true;
    }

    /// <summary>Takes <paramref name="tab"/> away with its form, asking nothing: its record is gone, or its changes were dealt with.</summary>
    protected void Drop(RecordTab<TForm> tab)
    {
        // Left waiting by a load that failed: the address is the next tab's. One a load still looks for opens yet, but not the tab's
        // own record: closed while its view was still loading, it would open again at the load's end.
        if (!LoadCommand.IsRunning || RecordToOpen == tab.RecordId)
        {
            StopOpeningRecord();
        }

        Tabs.Remove(tab);
        if (_wiring.Remove(tab, out var wiring))
        {
            wiring.Dispose();
        }

        tab.Form.Dispose();
        OpenBlank();
    }

    /// <summary>
    /// Deletes the record <paramref name="recordId"/> (<paramref name="delete"/>) once <paramref name="question"/> is answered
    /// Yes, asked as <paramref name="asker"/>'s question (a form's Delete, for its own; the view's own with none, the list's,
    /// for any). The tab holding it closes, as it's gone, or starts a new one (<see cref="OpensInPlace"/>), and the view loads again.
    /// </summary>
    protected Task DeleteRecordAsync(int recordId, TForm? asker, string question, Func<Task> delete) =>
        ConfirmedAsync(asker, question, async () =>
        {
            await delete();
            Tabs.MarkDeleted(recordId);
            if (Tabs.Holding(recordId) is { } open)
            {
                if (OpensInPlace && StartBlank is { } start)
                {
                    open.Open(0, start);
                }
                else
                {
                    Drop(open);
                }
            }

            await LoadCommand.ExecuteAsync();
        });

    /// <summary>Runs <paramref name="action"/> once <paramref name="question"/> is answered Yes, as <paramref name="asker"/>'s (the view's own with none).</summary>
    protected Task ConfirmedAsync(TForm? asker, string question, Func<Task> action) =>
        asker is IFormPartHost form ? form.RunWithConfirmationAsync(question, action) : RunWithConfirmationAsync(question, action);

    /// <summary>What runs <paramref name="asker"/>'s work and shows what it says: the form, or else the form showing (the view's part host).</summary>
    protected IScreenPartHost PartOf(TForm? asker) => asker is IScreenPartHost form ? form : this;

    /// <summary>
    /// A form shows another record, or none (<paramref name="showsSavedRecord"/> when it's a saved one): the list follows it
    /// while it's the one showing, and one opened, by its Save included, ends the new record's row.
    /// </summary>
    public void FormShowsAnother(TForm form, bool showsSavedRecord)
    {
        if (form != Form)
        {
            return;
        }

        if (showsSavedRecord)
        {
            ViewList?.EndNewRow();
        }

        ViewList?.SyncTreeSelection();
    }

    /// <summary>Runs <paramref name="merge"/> within each of <paramref name="forms"/>' own refresh, one inside another, so nothing the view's load writes is taken for an edit.</summary>
    protected static void RefreshingEach(IReadOnlyList<TForm> forms, Action merge) => RefreshingEach(forms, merge, 0);

    private static void RefreshingEach(IReadOnlyList<TForm> forms, Action merge, int from)
    {
        if (from == forms.Count)
        {
            merge();
            return;
        }

        forms[from].RefreshWith(() => RefreshingEach(forms, merge, from + 1));
    }

    IReadOnlyList<IUnsavedChangesScreen> IOpenForms.OpenForms => [.. Tabs.All.Select(tab => tab.Form)];

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing)
        {
            return;
        }

        foreach (var (tab, wiring) in _wiring)
        {
            wiring.Dispose();
            tab.Form.Dispose();
        }

        _wiring.Clear();
    }

    // IRecordScreen, for the Vim command line: the form showing's Save and Delete, and while none shows, nothing to do.
    ScreenCommand IRecordScreen.SaveCommand => (Form as IRecordScreen)?.SaveCommand ?? NothingToDo;

    ScreenCommand IRecordScreen.DeleteCommand => (Form as IRecordScreen)?.DeleteCommand ?? NothingToDo;

    // What the list asks of the view (IRecordListHost): the form showing, and its part host. The list's own work runs as the
    // form showing does, as the view's load does.
    bool IRecordListHost<TCheck>.IsDirty => Form?.HasUnsavedChanges == true;

    string? IRecordListHost<TCheck>.ErrorMessage => Runner.ErrorMessage;

    Task IRecordListHost<TCheck>.AfterUnsavedChangesAsync(Action then) => AfterUnsavedChangesAsync(then);

    // Every tab's check for the records a write takes: a move of several can take records two tabs hold with changes.
    IReadOnlyList<TCheck> IRecordListHost<TCheck>.SavedVersionsFor(IEnumerable<int>? ids)
    {
        var wanted = ids?.ToHashSet();
        return [.. Tabs.All.SelectMany(tab => (tab.Form as IRecordListHost<TCheck>)?.SavedVersionsFor(wanted) ?? [])];
    }

    // The list saved these records itself (a rename, a move): each form holding one takes its new saved time at the load.
    Task IRecordListHost<TCheck>.LoadAfterSavingAsync(IEnumerable<int> ids)
    {
        var saved = ids.ToList();
        foreach (var tab in Tabs.All)
        {
            tab.Form.FollowOwnSaveOf(saved);
        }

        return LoadCommand.ExecuteAsync();
    }

    bool IFormPartHost.IsBusyApplying => Form is IFormPartHost form ? form.IsBusyApplying : IsBusyApplying;

    Task IFormPartHost.RunWithConfirmationAsync(string question, Func<Task> action) => ConfirmedAsync(Form, question, action);

    void IFormPartHost.ApplyRefresh(Action merge) => ApplyRefresh(merge);

    BackgroundWork IScreenPartHost.Work => Form is IScreenPartHost form ? form.Work : Work;

    Task IScreenPartHost.RunSafelyAsync(Func<Task> action) => Form is IScreenPartHost form ? form.RunSafelyAsync(action) : RunSafelyAsync(action);

    void IScreenPartHost.LoadLatest<T>(IObservable<T> values, Func<T, CancellationToken, Task> load) => LoadLatest(values, load, () => Runner);

    void IScreenPartHost.ShowError(string? message)
    {
        if (Form is IScreenPartHost form)
        {
            form.ShowError(message);
        }
        else
        {
            ErrorMessage = message;
        }
    }

    void IScreenPartHost.ShowSuccess(string? message)
    {
        if (Form is IScreenPartHost form)
        {
            form.ShowSuccess(message);
        }
        else
        {
            SuccessMessage = message;
        }
    }

    void IScreenPartHost.ShowFailure(Exception exception, string? context)
    {
        if (Form is IScreenPartHost form)
        {
            form.ShowFailure(exception, context);
        }
        else
        {
            ShowFailure(exception, context);
        }
    }

    void IUndoRecorder.BeginUndoStep() => (Form as IUndoRecorder)?.BeginUndoStep();

    void IUndoRecorder.EndUndoStep() => (Form as IUndoRecorder)?.EndUndoStep();

    bool IUndoRecorder.IsEditPending
    {
        get => Form is IUndoRecorder form && form.IsEditPending;
        set
        {
            if (Form is IUndoRecorder form)
            {
                form.IsEditPending = value;
            }
        }
    }

    int IUndoRecorder.FormVersion => (Form as IUndoRecorder)?.FormVersion ?? 0;
}
