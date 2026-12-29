using System.Globalization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;

namespace ScheduleApp.Components.Layout;

/// <summary>A screen a tab shows. Only Home may show in several at once, each at an address of its own.</summary>
/// <param name="Entry">The screen, as the Menu lists it.</param>
/// <param name="Address">Its address, or this Home's: "home", "home/2".</param>
public sealed record OpenScreen(MenuEntry Entry, string Address)
{
    public bool IsHome => Entry == MenuEntry.Home;
}

/// <summary>A tab of the window, as the strip draws it.</summary>
/// <param name="Key">What tells it from the others, whatever it shows.</param>
/// <param name="Module">The module of what it shows, whose icon it has.</param>
/// <param name="Screen">The screen it shows.</param>
/// <param name="Record">The record it shows; null in a screen that opens none.</param>
/// <param name="Form">The form that may hold unsaved changes, if it has one.</param>
/// <param name="Waiting">The address of the record it has yet to open; null once it's open.</param>
/// <param name="IsShowing">Whether it's the one the window shows.</param>
public sealed record WorkspaceTab(object Key, MenuModule Module, OpenScreen Screen, WorkspaceRecord? Record, IUnsavedChangesScreen? Form, string? Waiting, bool IsShowing)
{
    /// <summary>The name on it: its screen's, whichever record it shows.</summary>
    public string Title => Screen.Entry.TabName;

    /// <summary>Its name with its record's, which tells it from another at the same screen: "Purchase Orders: PO-2026-0012".</summary>
    public string FullTitle => Record is { } record ? $"{Title}: {record.Name}" : Title;

    public string Address => Waiting ?? Record?.Address ?? Screen.Address;

    public bool IsDirty => Form is { HasUnsavedChanges: true };
}

/// <summary>
/// The window's tabs (docs/adr/0022). What's picked, wherever (the Menu, Find, a Home, a list, New), takes the place of
/// what the tab showing has, asking first about its unsaved changes. A tab is added only by the strip's + and for a record opened
/// from inside another, beside it. Each has a history of its own, which Back and Forward go through. A screen, or a saved record, that
/// another tab has is gone to there: each has one state. The address says what shows, and each screen's state owns its forms. One per
/// page the window loads.
/// </summary>
public sealed class WorkspaceState : IDisposable
{
    /// <summary>The most tabs open at once (docs/adr/0022).</summary>
    public const int MostTabs = 20;

    private static readonly string NoRoom = FormattableString.Invariant($"Limit of {MostTabs} tabs reached. Close one first.");

    private readonly NavigationManager _navigation;
    private readonly Confirmations _confirmations;
    private readonly Notices _notices;
    private readonly SettingsSections _settings;
    private readonly IDisposable _moves;
    private readonly IReadOnlyList<IWorkspaceView> _views;
    private readonly List<Tab> _tabs = [];

    // Moves asked for that the web view hasn't made yet, oldest first. A refused one goes with the next that's made.
    private readonly List<Move> _asked = [];

    private Tab? _active;

    // What the move about to be asked for is to do, where it isn't what its address alone says.
    private Intent _intent;
    private int? _step;

    // The address the tabs last followed.
    private string? _arrivedAt;

    // Whether the error showing is NoRoom, which goes once there's room.
    private bool _saysNoRoom;

    // What opens a tab can come on any thread (a load's end); the tabs are read on the page's.
    private readonly Lock _gate = new();

    public WorkspaceState(NavigationManager navigation, IEnumerable<IWorkspaceView> views, Confirmations confirmations, Notices notices, SettingsSections settings)
    {
        _navigation = navigation;
        _confirmations = confirmations;
        _notices = notices;
        _settings = settings;
        _views = [.. views];
        notices.Changed += OnNotice;
        navigation.LocationChanged += OnMoved;
        _moves = navigation.RegisterLocationChangingHandler(OnMoving);
        foreach (var view in _views)
        {
            view.Changed += OnViewsChanged;
            view.MayAddTab = HasRoom;
        }

        Arrive(_navigation.ScreenPath(), isReplaced: false);
    }

    /// <summary>What a move does to the tabs.</summary>
    private enum Intent
    {
        /// <summary>Not said: a link opens beside, and any other move takes the tab showing, unless changes would go with it.</summary>
        Unsaid,

        /// <summary>It takes the tab showing, whose unsaved changes have been asked about.</summary>
        InPlace,

        /// <summary>It opens in a tab of its own beside the one showing.</summary>
        Beside,

        /// <summary>It opens in a tab of its own after the rest.</summary>
        Last,
    }

    /// <summary>A tab: the screen it shows, the record it has there, and where it has been.</summary>
    private sealed class Tab(OpenScreen screen)
    {
        public OpenScreen Screen { get; set; } = screen;

        /// <summary>The key of its record in its screen's view (<see cref="WorkspaceRecord.Key"/>); null in a screen that opens none.</summary>
        public object? Record { get; set; }

        /// <summary>
        /// The addresses it has shown, a new record's as its screen's and any Home's as "home": neither is there to come back to as it was.
        /// </summary>
        public List<string> History { get; } = [];

        /// <summary>Which of them shows.</summary>
        public int At { get; set; } = -1;

        /// <summary>Whether it's been closed, and goes as the window leaves it (<see cref="RemoveLeft"/>).</summary>
        public bool IsLeaving { get; set; }

        /// <summary>Whether it leaves with unsaved changes, thrown away. Any others were typed since it was closed.</summary>
        public bool IsThrownAway { get; set; }

        public bool IsClosed { get; set; }
    }

    /// <summary>A move asked for: where to, and the tab that will show it.</summary>
    /// <param name="Path">The address.</param>
    /// <param name="Tab">The tab, which is new when the strip hasn't got it yet.</param>
    /// <param name="Record">The record it will have.</param>
    /// <param name="IsLast">Whether a new tab goes after the rest, not beside the one showing.</param>
    /// <param name="Closes">The Home something open already was picked on, which closes.</param>
    /// <param name="Step">Where in the tab's history the address is, for Back and Forward.</param>
    private sealed record Move(string Path, Tab Tab, object? Record, bool IsLast, Tab? Closes, int? Step);

    /// <summary>Raised when the tabs change, or whether there's anything to go back or forward to; on any thread.</summary>
    public event Action? Changed;

    /// <summary>Whether the tab showing has something before what it shows, and after it.</summary>
    public bool CanGoBack => StepTo(-1) is not null;

    /// <inheritdoc cref="CanGoBack"/>
    public bool CanGoForward => StepTo(1) is not null;

    /// <summary>The tabs, in their order along the strip.</summary>
    public IReadOnlyList<WorkspaceTab> Tabs
    {
        get
        {
            lock (_gate)
            {
                return [.. _tabs.Select(Drawn)];
            }
        }
    }

    /// <summary>Whether a tab may be closed: any but the only one, as there'd be nothing to show.</summary>
    public static bool CanClose(IReadOnlyList<WorkspaceTab> tabs) => tabs.Count > 1;

    /// <summary>
    /// Shows <paramref name="address"/> in the tab showing, once Settings and that tab's unsaved changes are dealt with; or goes to the tab
    /// that has it. False when it stays. A screen showing already is left where it is, whichever record it's on.
    /// </summary>
    public async Task<bool> OpenAsync(string address)
    {
        if (_settings.IsOpen && !await MayLeaveSettingsAsync())
        {
            return false;
        }

        var path = _navigation.ScreenPath(address);
        if (At(path) is not { } screen)
        {
            _navigation.NavigateTo(address);
            return true;
        }

        if (_active is { } active)
        {
            if (!active.IsLeaving && (active.Screen == screen ? path == screen.Address : active.Screen.IsHome && screen.IsHome))
            {
                _settings.Close();
                return true;
            }

            if (active.Screen != screen && (screen.IsHome || TabAt(path) is null) && !await MayReplaceAsync(active, isKept: false))
            {
                return false;
            }
        }

        Go(screen.IsHome ? FreeHome() : address, Intent.InPlace);
        return true;
    }

    /// <summary>Shows <paramref name="address"/>, a record opened from inside another, in a tab beside the one showing; or goes to the tab that has it.</summary>
    public void OpenBeside(string address) => Go(address, Intent.Beside);

    /// <summary>Opens a Home in a tab after the rest: the strip's +.</summary>
    public void OpenHome()
    {
        if (HasRoom())
        {
            Go(FreeHome(), Intent.Last);
        }
    }

    /// <summary>Shows <paramref name="tab"/>.</summary>
    public void Show(WorkspaceTab tab)
    {
        // A view that isn't showing has no page to follow its address yet: made the one it shows now, its page opens on it, not on
        // the one it showed last until its load is done.
        if (tab.Screen != _active?.Screen)
        {
            tab.Record?.Activate(null);
        }

        // On its way to another, the window has to come back to the one it's at.
        if (_asked.Count > 0 || !string.Equals(_navigation.ScreenPath(), tab.Address, StringComparison.OrdinalIgnoreCase))
        {
            _navigation.NavigateTo(tab.Address);
        }
    }

    /// <summary>
    /// Shows the tab <paramref name="by"/> along from the one showing, round from the last to the first, and waits for it to. False when
    /// it's the same tab still.
    /// </summary>
    public async Task<bool> StepAsync(int by)
    {
        var tabs = Tabs;
        if (tabs.Count == 0)
        {
            return false;
        }

        var at = tabs.ToList().FindIndex(tab => tab.IsShowing);
        var next = tabs[at < 0 ? (by > 0 ? 0 : tabs.Count - 1) : (at + by + tabs.Count) % tabs.Count];
        if (next.IsShowing)
        {
            return false;
        }

        Show(next);
        return await ArriveAsync(tab => tab.Key == next.Key);
    }

    /// <summary>
    /// Back (<paramref name="by"/> -1) and Forward (1): shows what the tab showing had before, or after, once its unsaved changes are
    /// dealt with, and waits for it to. False when it stays.
    /// </summary>
    public async Task<bool> StepHistoryAsync(int by)
    {
        if (_active is not { } tab || StepTo(by) is not { } wanted || (_settings.IsOpen && !await MayLeaveSettingsAsync())
            || !await MayReplaceAsync(tab, isKept: ScreenOf(tab.History[wanted]) == tab.Screen) || StepTo(by) is not { } at || tab != _active)
        {
            return false;
        }

        var entry = tab.History[at];
        _step = at;
        Go(entry == HomeAddress ? FreeHome() : entry, Intent.InPlace);
        return await ArriveAsync(shown => shown.Key == tab && tab.At == at);
    }

    /// <summary>Closes the tab showing, as its ✕ does. False when it stays.</summary>
    public async Task<bool> CloseShowingAsync() => Tabs.FirstOrDefault(tab => tab.IsShowing) is { } showing && await CloseAsync(showing);

    /// <summary>
    /// Closes <paramref name="tab"/>, the one after it (or else before it) showing in its place. One with unsaved changes is shown first,
    /// then asked about. It goes as the window leaves it, however late a busy PC does, and it's true once it has. It stays on Cancel, when its
    /// Save is refused, as the only one, and when it's gone back to, picked into or, with nothing thrown away, typed in before it goes.
    /// </summary>
    public async Task<bool> CloseAsync(WorkspaceTab tab)
    {
        if (tab.Key is not Tab closing || NextTo(closing) is null)
        {
            return false;
        }

        if (tab.IsDirty && !closing.IsThrownAway && closing != _active)
        {
            Show(tab);
            await ArriveAsync(shown => shown.Key == closing);
        }

        if (!await MayReplaceAsync(closing, isKept: false) || NextTo(closing) is not { } next)
        {
            return false;
        }

        // The window moves on first, so the closing one's page doesn't put another record's address in its place. Locked since, it doesn't
        // move, and the tab stays.
        if (IsWanted(closing))
        {
            Show(next);
            if (closing == _active && !_asked.Exists(move => move.Tab == next.Key))
            {
                return false;
            }
        }

        (closing.IsLeaving, closing.IsThrownAway) = (true, IsDirty(closing));
        RemoveLeft();
        ClearNoRoom();
        Changed?.Invoke();
        await ArriveAsync(_ => !closing.IsLeaving);
        return closing.IsClosed;
    }

    /// <summary>
    /// The tab that shows once <paramref name="tab"/> is closed: another that shows already, or else the one after it, or before it, that isn't
    /// closed too; null when there's none, or it's gone itself.
    /// </summary>
    private WorkspaceTab? NextTo(Tab tab)
    {
        lock (_gate)
        {
            var at = _tabs.IndexOf(tab);
            IEnumerable<Tab> others = [.. _tabs.Where(other => other == _active), .. _tabs.Skip(at + 1), .. _tabs.Take(at).Reverse()];
            return at >= 0 && others.FirstOrDefault(other => other != tab && !other.IsLeaving) is { } next ? Drawn(next) : null;
        }
    }

    /// <summary>Whether the window shows <paramref name="tab"/>, or is on its way to.</summary>
    private bool IsWanted(Tab tab) => tab == _active || _asked.Exists(move => move.Tab == tab);

    // The tabs closed that the window has left go, but for one typed in since.
    private void RemoveLeft()
    {
        List<Tab> left;
        lock (_gate)
        {
            left = _tabs.FindAll(tab => tab.IsLeaving && !IsWanted(tab));
        }

        foreach (var tab in left)
        {
            tab.IsLeaving = false;
            if (!tab.IsThrownAway && IsDirty(tab))
            {
                continue;
            }

            lock (_gate)
            {
                _tabs.Remove(tab);
                tab.IsClosed = true;
            }

            // Before the next one goes: a record that's open and has no tab is given one (OnViewsChanged).
            Release(tab.Screen, tab.Record);
        }
    }

    private async Task<bool> MayLeaveSettingsAsync()
    {
        if (_settings.IsAtWork)
        {
            _settings.SayAtWork();
            return false;
        }

        return await _settings.MayLeaveAsync();
    }

    /// <summary>
    /// Whether what <paramref name="tab"/> has may go: it has no unsaved changes, or the user, asked, had them saved or thrown away.
    /// </summary>
    /// <param name="tab">The tab.</param>
    /// <param name="isKept">Whether its form is there yet once it's gone, for what comes next in its view: it's put back as it was saved.</param>
    private async Task<bool> MayReplaceAsync(Tab tab, bool isKept)
    {
        WorkspaceTab before;
        lock (_gate)
        {
            before = Drawn(tab);
        }

        // Thrown away as it was closed, they aren't asked about again.
        if (before is not { IsDirty: true, Form: { } form } || (tab.IsThrownAway && !isKept))
        {
            return true;
        }

        // Its page may not be up yet to answer what its form asks.
        using (form is ScreenState screen ? _confirmations.AnswerFor(screen) : null)
        {
            // A screen that opens no records has the one form.
            if (!await form.ResolveUnsavedChangesAsync(revert: isKept || before.Record is null))
            {
                return false;
            }
        }

        // A new record saved moves its page to its own address. Until that's done, it would take the window back from where it goes next.
        // Typed in meanwhile, it stays.
        var isThrownAway = form.HasUnsavedChanges;
        if (tab == _active && tab.Record is not null)
        {
            await ArriveAsync(shown => string.Equals(shown.Address, _navigation.ScreenPath(), StringComparison.OrdinalIgnoreCase));
        }

        return isThrownAway || !form.HasUnsavedChanges;
    }

    // The web view tells of a new address a moment after it's asked for one, and a record's page follows it after that: until then
    // the tab left is the one that shows. A move that's refused never comes, so it's waited for only so long.
    private async Task<bool> ArriveAsync(Func<WorkspaceTab, bool> isThere)
    {
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Look()
        {
            if (Tabs.Any(tab => tab.IsShowing && isThere(tab)))
            {
                arrived.TrySetResult();
            }
        }

        Changed += Look;
        try
        {
            Look();
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(1));
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            Changed -= Look;
        }
    }

    private bool HasRoom()
    {
        lock (_gate)
        {
            if (_tabs.Count < MostTabs)
            {
                return true;
            }
        }

        _notices.ShowError(NoRoom);
        _saysNoRoom = true;
        return false;
    }

    private void OnNotice(NoticeKind kind, string? message)
    {
        if (kind == NoticeKind.Error)
        {
            _saysNoRoom = false;
        }
    }

    // There's room again: what said there wasn't goes.
    private void ClearNoRoom()
    {
        if (_saysNoRoom && Tabs.Count < MostTabs)
        {
            _notices.ShowError(null);
        }
    }

    private void Go(string address, Intent intent)
    {
        _intent = intent;
        try
        {
            _navigation.NavigateTo(address);
        }
        finally
        {
            (_intent, _step) = (Intent.Unsaid, null);
        }
    }

    // Before the window moves, so the page that opens finds the record its tab has.
    private ValueTask OnMoving(LocationChangingContext context)
    {
        // The router hears of a move before this does, and the page it opens may move on at once.
        if (_arrivedAt != _navigation.ScreenPath())
        {
            Arrive(_navigation.ScreenPath(), isReplaced: false);
        }

        var path = _navigation.ScreenPath(context.TargetLocation);
        if (At(path) is { } screen)
        {
            // There's no room for it, or it's a closed tab's page putting its own address right: the window is on its way to another.
            if (Plan(path, screen, context.IsNavigationIntercepted) is not { } move
                || (move.Tab.IsLeaving && context.HistoryEntryState == AddressMove.Replaced))
            {
                context.PreventNavigation();
                return ValueTask.CompletedTask;
            }

            // Closed or not, the tab is wanted again.
            (move.Tab.IsLeaving, move.Tab.IsThrownAway) = (false, false);
            _asked.Add(move);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>What a move to <paramref name="path"/> does to the tabs; null when it needs one there's no room for, which is said.</summary>
    private Move? Plan(string path, OpenScreen screen, bool isLink)
    {
        var active = _active;
        if (TabAt(path) is { } open)
        {
            return MoveTo(open, path, isLink);
        }

        // Within a record screen the record showing gives way: its view asks about it.
        var isBeside = _intent is Intent.Beside or Intent.Last
            || (_intent == Intent.Unsaid && active is not null && active.Screen != screen && !active.Screen.IsHome && (isLink || IsDirty(active)));
        if (isBeside && _intent != Intent.Last && active?.Screen == screen)
        {
            isBeside = false;
        }

        if (isBeside && !HasRoom())
        {
            return null;
        }

        var tab = isBeside || active is null ? new Tab(screen) : active;
        var record = tab == active && tab.Screen == screen ? tab.Record : ViewOf(screen)?.ShowBlank(IsTaken);
        return new(path, tab, record, _intent == Intent.Last, null, _step);
    }

    /// <summary>A move to <paramref name="open"/>, the tab that has <paramref name="path"/> already.</summary>
    private Move MoveTo(Tab open, string path, bool isLink)
    {
        var active = _active;
        // Left before its record was read, it opens it now.
        if (open != active && WaitingOf(open) is { } waiting)
        {
            RecordOf(open)?.Activate(IdOf(waiting));
        }

        var isPicked = _intent == Intent.InPlace || (_intent == Intent.Unsaid && isLink);
        return new(path, open, open.Record, false, open != active && isPicked && active is { Screen.IsHome: true } ? active : null, open == active ? _step : null);
    }

    private bool IsTaken(object record)
    {
        lock (_gate)
        {
            return _tabs.Exists(tab => tab.Record == record) || _asked.Exists(move => move.Record == record);
        }
    }

    private void OnMoved(object? sender, LocationChangedEventArgs e) => Arrive(_navigation.ScreenPath(), e.HistoryEntryState == AddressMove.Replaced);

    // The window shows path now. While it's one no screen is at (the start's), its page moves on from it.
    private void Arrive(string path, bool isReplaced)
    {
        _arrivedAt = path;
        if (At(path) is { } screen)
        {
            var asked = _asked.FindLastIndex(move => string.Equals(move.Path, path, StringComparison.OrdinalIgnoreCase));
            var move = asked < 0 ? null : _asked[asked];
            _asked.RemoveRange(0, asked + 1);

            // Not told of beforehand, or the tab has closed meanwhile: as the address alone says.
            if (move is null or { Tab.IsClosed: true })
            {
                move = Plan(path, screen, isLink: false);
            }

            if (move is not null)
            {
                Take(move, screen, isReplaced);
            }
        }

        RemoveLeft();
        ClearNoRoom();
        Changed?.Invoke();
    }

    private void Take(Move move, OpenScreen screen, bool isReplaced)
    {
        var tab = move.Tab;
        (OpenScreen Screen, object? Record) left;
        lock (_gate)
        {
            if (!_tabs.Contains(tab))
            {
                _tabs.Insert(move.IsLast || _active is null ? _tabs.Count : _tabs.IndexOf(_active) + 1, tab);
            }

            if (move.Closes is { } home)
            {
                _tabs.Remove(home);
                home.IsClosed = true;
            }

            left = (tab.Screen, tab.Record);
            (tab.Screen, tab.Record) = (screen, move.Record);
            Remember(tab, EntryOf(move.Path, screen), move.Step, isReplaced || tab != _active);
            _active = tab;
        }

        if (left.Record != move.Record)
        {
            Release(left.Screen, left.Record);
        }
    }

    // A new record's place is the next one's in its screen: it's gone from its form by then.
    private void Remember(Tab tab, string entry, int? step, bool isReplaced)
    {
        var history = tab.History;
        if (step is { } at && at < history.Count)
        {
            tab.At = at;
            isReplaced = true;
        }

        if (tab.At < 0)
        {
            history.Add(entry);
            tab.At = 0;
            return;
        }

        if (isReplaced || history[tab.At] == entry || (IsNew(history[tab.At]) && ScreenOf(history[tab.At]) == tab.Screen))
        {
            history[tab.At] = entry;
        }
        else
        {
            history.RemoveRange(tab.At + 1, history.Count - tab.At - 1);
            history.Add(entry);
            tab.At++;
        }

        // One that couldn't be read gave its place back to the one before it.
        if (tab.At > 0 && history[tab.At - 1] == entry)
        {
            history.RemoveAt(tab.At--);
        }
    }

    private string EntryOf(string path, OpenScreen screen) =>
        screen.IsHome ? HomeAddress
        : ViewOf(screen) is { Form: null } && path.StartsWith(screen.Address + "/new", StringComparison.OrdinalIgnoreCase) ? screen.Address
        : path;

    /// <summary>Whether <paramref name="entry"/> is a new record's.</summary>
    private bool IsNew(string entry) => ScreenOf(entry) is { } screen && ViewOf(screen) is { Form: null } && entry == screen.Address;

    /// <summary>Whether <paramref name="entry"/> is that of a record deleted since.</summary>
    private bool IsDeleted(string entry) => IdOf(entry) is { } id && ScreenOf(entry) is { } screen && ViewOf(screen)?.IsDeleted(id) == true;

    /// <summary>The id at the end of a saved record's address; null at the end of a screen's.</summary>
    private static int? IdOf(string address) =>
        int.TryParse(address[(address.LastIndexOf('/') + 1)..], CultureInfo.InvariantCulture, out var id) ? id : null;

    private static OpenScreen? ScreenOf(string entry) => At(entry);

    /// <summary>
    /// Where in the history of the tab showing Back or Forward goes; null when there's nothing that way. Past what shows already, what
    /// another tab has, and a record that's no longer there: a new one in the screen showing, or one deleted.
    /// </summary>
    private int? StepTo(int by)
    {
        if (_active is not { } tab)
        {
            return null;
        }

        lock (_gate)
        {
            for (var at = tab.At + by; at >= 0 && at < tab.History.Count; at += by)
            {
                var entry = tab.History[at];
                if (entry == HomeAddress ? !tab.Screen.IsHome
                    : entry != tab.History[tab.At] && (TabAt(entry) is not { } open || open == tab) && !(IsNew(entry) && ScreenOf(entry) == tab.Screen) && !IsDeleted(entry))
                {
                    return at;
                }
            }
        }

        return null;
    }

    private void Release(OpenScreen screen, object? record)
    {
        if (record is not null && !IsTaken(record))
        {
            ViewOf(screen)?.Records.FirstOrDefault(open => open.Key == record)?.Release();
        }
    }

    private static string HomeAddress => MenuEntry.Home.Address!;

    // The first of home, home/2, home/3… that no tab is at.
    private string FreeHome()
    {
        lock (_gate)
        {
            return Enumerable.Range(1, _tabs.Count + 1).Select(n => n == 1 ? HomeAddress : FormattableString.Invariant($"{HomeAddress}/{n}"))
                .First(address => !_tabs.Exists(tab => tab.Screen.Address == address));
        }
    }

    private static OpenScreen? At(string path) =>
        AppMenu.ScreenAt(path) is { } entry ? new(entry, entry == MenuEntry.Home ? path.ToLowerInvariant() : entry.Address!) : null;

    private IWorkspaceView? ViewOf(OpenScreen screen) => _views.FirstOrDefault(view => view.Address == screen.Address);

    private WorkspaceRecord? RecordOf(Tab tab) => tab.Record is { } key ? ViewOf(tab.Screen)?.Records.FirstOrDefault(record => record.Key == key) : null;

    private bool IsDirty(Tab tab)
    {
        lock (_gate)
        {
            return Drawn(tab).IsDirty;
        }
    }

    private WorkspaceTab Drawn(Tab tab)
    {
        var record = RecordOf(tab);
        return new(tab, AppMenu.ModuleOf(tab.Screen.Entry), tab.Screen, record, record?.Form ?? ViewOf(tab.Screen)?.Form, WaitingOf(tab), tab == _active);
    }

    /// <summary>
    /// The address of the saved record <paramref name="tab"/> was to show and never got to, as another tab showed before its view had read
    /// it; null for any other, or once another tab has the record.
    /// </summary>
    private string? WaitingOf(Tab tab)
    {
        lock (_gate)
        {
            return RecordOf(tab) is { IsBlank: true } && tab.At >= 0 && tab.History[tab.At] is var entry && ScreenOf(entry) == tab.Screen && !IsNew(entry)
                && !_tabs.Exists(other => HasRecordAt(other, entry)) ? entry : null;
        }
    }

    private bool HasRecordAt(Tab tab, string path) => string.Equals(RecordOf(tab)?.Address, path, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The tab that shows <paramref name="path"/>: a record's, or a screen's that opens none. A record screen's bare address is the tab
    /// showing's, if it's at that screen: any other tab there has a record of its own.
    /// </summary>
    private Tab? TabAt(string path)
    {
        if (At(path) is not { } screen)
        {
            return null;
        }

        lock (_gate)
        {
            return ViewOf(screen) is not { Form: null } ? _tabs.Find(tab => tab.Screen == screen)
                : string.Equals(path, screen.Address, StringComparison.OrdinalIgnoreCase) ? (_active?.Screen == screen ? _active : null)
                : _tabs.Find(tab => tab.Screen == screen && HasRecordAt(tab, path))
                    ?? _tabs.Find(tab => tab.Screen == screen && string.Equals(WaitingOf(tab), path, StringComparison.OrdinalIgnoreCase));
        }
    }

    // A record its view opened to be kept (the orders Reorder Stock makes) has a tab, beside the others of its screen or the one showing.
    private void OnViewsChanged()
    {
        foreach (var view in _views)
        {
            foreach (var record in view.Records.Where(record => record.IsKept && !IsTaken(record.Key)))
            {
                var screen = At(view.Address)!;
                var tab = new Tab(screen) { Record = record.Key, At = 0 };
                tab.History.Add(record.Address);
                lock (_gate)
                {
                    var last = _tabs.FindLastIndex(open => open.Screen == screen);
                    _tabs.Insert((last >= 0 ? last : _active is null ? _tabs.Count - 1 : _tabs.IndexOf(_active)) + 1, tab);
                }
            }
        }

        ClearNoRoom();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _moves.Dispose();
        _notices.Changed -= OnNotice;
        _navigation.LocationChanged -= OnMoved;
        foreach (var view in _views)
        {
            view.Changed -= OnViewsChanged;
            view.MayAddTab = null;
        }
    }
}
