using System.Reactive.Disposables;
using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Controls;

/// <summary>
/// A record view's page (Sub-Recipes): its address names the tab showing, so the browser's Back and Forward step
/// between the tabs and records shown. A saved record's tab is at sub-recipes/42; a new one's at sub-recipes/new/3,
/// the tab's own number (RecordTab.Number), which still finds the tab once it's saved; and the view with no tab open at
/// sub-recipes. An address names what to show (a record opens as a pick in the list would, in its tab or the preview
/// tab), and what the view shows goes into the address: a tab shown or opened adds the address to the history, while a new
/// record saved, or the view's bare address, has its place taken.
/// </summary>
public abstract class RecordViewBase<TView, TForm> : ScreenBase<TView>
    where TView : ScreenState, IRecordView<TForm>
    where TForm : ScreenState, ITabForm, IDisposable
{
    /// <summary>The address last acted on, so the same one given again opens nothing.</summary>
    private (int? Id, int? Number) _addressOpened;

    /// <summary>The tab, the record it held, and whether it was still reading it, as the address last followed them.</summary>
    private (RecordTab<TForm>? Tab, int RecordId, bool IsOpening) _followed;

    /// <summary>The address last given to the page, so being drawn again with it does nothing.</summary>
    private (int? Id, int? Number) _addressGiven;

    /// <summary>
    /// The addresses the page has moved to that haven't come back to it yet, oldest first. The web view answers a move only
    /// once its page has made it, and NavigationManager.Uri is the old address until then: one pick changes its tab several
    /// times over, and each change added the record to the history again, so Back took as many presses to leave it.
    /// </summary>
    private readonly List<string> _moves = [];

    /// <summary>When the last of <see cref="_moves"/> was asked for (TimeProvider.GetTimestamp).</summary>
    private long _movedAt;

    /// <summary>
    /// How long a move has to come back, which takes milliseconds. One that hasn't was refused, and never will, and nothing tells
    /// the page so. None is asked for while one would be (<see cref="IsHeld"/>), but one lost would hold the address for good.
    /// </summary>
    private static readonly TimeSpan MoveLimit = TimeSpan.FromSeconds(2);

    private TimeProvider Clock => field ??= PageServices.GetService<TimeProvider>() ?? TimeProvider.System;

    /// <summary>A saved record in the address, opened in its tab or the preview tab.</summary>
    [Parameter] public int? Id { get; set; }

    /// <summary>A tab's own number in the address, a new record's (sub-recipes/new/3).</summary>
    [Parameter] public int? Number { get; set; }

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private IServiceProvider PageServices { get; set; } = null!;

    /// <summary>The view's address, "sub-recipes".</summary>
    protected abstract string AddressRoot { get; }

    /// <summary>The address of <paramref name="tab"/>, or the view's own with none.</summary>
    protected string AddressOf(RecordTab<TForm>? tab) => RecordAddress.Of(AddressRoot, tab);

    private string AddressOf(int? id, int? number) => RecordAddress.Of(AddressRoot, id, number);

    /// <summary>A tab's ✕ on the strip (RecordTabStrip): asks about its changes first, showing it, and stays on Cancel.</summary>
    protected Task CloseTabAsync(RecordTab<TForm> tab) => State!.CloseTabAsync(tab);

    // The record in the address is the load's to open, at its end, its list fresh only then. A tab's number is shown now.
    protected override void OnInitialized()
    {
        base.OnInitialized();
        var view = State!;
        view.Tabs.Changed += OnTabsChanged;
        view.Tabs.GivingWay += OnGivingWay;
        AddSubscription(Disposable.Create(() =>
        {
            view.Tabs.Changed -= OnTabsChanged;
            view.Tabs.GivingWay -= OnGivingWay;
        }));

        // What Settings changed (a unit, a role, a default) reaches the view and every tab as Settings closes over it.
        _settings = PageServices.GetService<ISettingsDialog>();
        if (_settings is { } settings)
        {
            settings.Changed += OnHeldChanged;
            AddSubscription(Disposable.Create(() => settings.Changed -= OnHeldChanged));
            AddSubscription(settings.OnClosed(() => view.LoadCommand.ExecuteAsync()));
        }

        _lock = PageServices.GetService<AppLock>();
        if (_lock is { } appLock)
        {
            appLock.Changed += OnHeldChanged;
            AddSubscription(Disposable.Create(() => appLock.Changed -= OnHeldChanged));
        }

        _addressOpened = _addressGiven = (Id, Number);
        if (Id is { } id)
        {
            view.OpenRecordOnLoad(id);
        }
        else
        {
            view.StopOpeningRecord();
            if (Number is { } number)
            {
                view.ShowNumbered(number);
            }

            FollowTab(replace: true);
        }
    }

    // An address that changed: Back, Forward, a link from another screen, a tab clicked. Not the one the view opened on,
    // which this is called for too, once the load is back.
    protected override async Task OnParametersSetAsync()
    {
        if ((Id, Number) == _addressGiven)
        {
            return;
        }

        _addressGiven = (Id, Number);
        if (IsOvertaken(AddressOf(Id, Number)) || (Id, Number) == _addressOpened)
        {
            return;
        }

        _addressOpened = (Id, Number);
        if (Id is { } id)
        {
            State!.OpenRecord(id);

            // Not in the list: added since by another PC, or gone. The list is read again, as when the view opens.
            if (State.IsOpeningRecord)
            {
                await State.LoadCommand.ExecuteAsync();
            }
        }
        else
        {
            State!.StopOpeningRecord();
            if (Number is { } number)
            {
                State.ShowNumbered(number);
            }
        }

        // The tab the address found, under its own address: a new record's, saved since, is at its record's now.
        FollowTab(replace: true);
    }

    /// <summary>
    /// Whether <paramref name="given"/> is a move of the page's own (<see cref="_moves"/>) that another has followed since: the
    /// view shows the later one, whose address is on its way. Any other address is the user's (Back, Forward, a link), and
    /// what the page asked for before it no longer counts.
    /// </summary>
    private bool IsOvertaken(string given)
    {
        ForgetRefusedMoves();
        var at = _moves.IndexOf(given);
        _moves.RemoveRange(0, at < 0 ? _moves.Count : at + 1);
        return _moves.Count > 0;
    }

    private void ForgetRefusedMoves()
    {
        if (_moves.Count > 0 && Clock.GetElapsedTime(_movedAt) > MoveLimit)
        {
            _moves.Clear();
        }
    }

    /// <summary>The page has gone: the window shows another view, or another visit's page shows this one.</summary>
    private bool _isGone;

    // A record in the address is waited for no more: a load has opened it or found it gone (deleted), or another was picked.
    // The address is the tab showing's then, in the place of the one that opened nothing.
    protected override void OnStateChanged(string? propertyName)
    {
        base.OnStateChanged(propertyName);
        if (propertyName == nameof(IRecordView<>.IsOpeningRecord))
        {
            FollowOnceDone(replace: true);
        }
    }

    // The tab showing changed, or its record did: on whichever thread changed it.
    private void OnTabsChanged() => FollowOnceDone(replace: false);

    // Now: by the next turn the tab has another record.
    private void OnGivingWay() => FollowTab(replace: false);

    private ISettingsDialog? _settings;

    private AppLock? _lock;

    /// <summary>
    /// Whether the address stays as it is for now, whatever the tabs do: a locked window refuses a move (MainLayout), and one
    /// would close Settings over the view, or have it ask about its changes, for a tab that changed under it.
    /// </summary>
    private bool IsHeld => _lock is { IsLocked: true } || _settings is { IsOpen: true };

    private void OnHeldChanged()
    {
        if (!IsHeld)
        {
            FollowOnceDone(replace: false);
        }
    }

    /// <summary>A change is waiting to be followed, and takes any that come before then along.</summary>
    private bool _isFollowing;

    /// <summary>Whether a change waiting to be followed takes the address's place (<see cref="FollowTab"/>).</summary>
    private bool _isReplacing;

    // Followed on the dispatcher's next turn, once what changed the tabs is done: a record opened in a tab of its own adds the
    // tab first, the one before still showing.
    private void FollowOnceDone(bool replace) => _ = InvokeAsync(async () =>
    {
        _isReplacing |= replace;
        if (_isFollowing)
        {
            return;
        }

        _isFollowing = true;
        await Task.Yield();
        (_isFollowing, replace, _isReplacing) = (false, _isReplacing, false);
        FollowTab(replace);
    });

    /// <summary>
    /// Moves the address to the tab showing. A tab shown, opened or showing another record adds to the history, so Back
    /// returns to the one before; a new record that's been saved, one that couldn't be read, or the view's bare address, has its place taken
    /// (<paramref name="replace"/> too), so Back doesn't come back to an address that names the same tab. Only while the
    /// address is still this view's: a change that comes in after a link, Back or the activity bar has left it (a load
    /// still running, a change queued before the page went) would otherwise take the window back to the view. While the
    /// window is locked or Settings is open, once it no longer is (<see cref="IsHeld"/>).
    /// </summary>
    private void FollowTab(bool replace)
    {
        var view = State!;
        if (_isGone || view.IsOpeningRecord)
        {
            return;
        }

        var current = Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].Trim('/');
        if (!IsOwnAddress(current))
        {
            return;
        }

        if (IsHeld)
        {
            _isReplacing |= replace;
            return;
        }

        ForgetRefusedMoves();
        if (_moves is [.., var last])
        {
            current = last;
        }

        var tab = view.Tabs.Active;
        var recordId = tab?.RecordId ?? 0;
        var address = AddressOf(tab);
        var isSameTab = tab is not null && tab == _followed.Tab;
        var saved = isSameTab && _followed.RecordId == 0 && recordId > 0;

        // Its record couldn't be read, or is gone, and never showed: left in the history, Back would come to it, fail again and
        // add to the history again, never getting past it.
        var neverShown = isSameTab && _followed.IsOpening && !tab!.IsOpening && _followed.RecordId != recordId;
        _followed = (tab, recordId, tab?.IsOpening ?? false);
        if (!string.Equals(current, address, StringComparison.OrdinalIgnoreCase))
        {
            _moves.Add(address);
            _movedAt = Clock.GetTimestamp();
            MoveAddressTo(address, replace || saved || neverShown || string.Equals(current, AddressRoot, StringComparison.OrdinalIgnoreCase));
        }

        _addressOpened = tab is null ? (null, null) : recordId > 0 ? (recordId, null) : (null, tab.Number);
    }

    /// <summary>Whether <paramref name="path"/> is this view's: "sub-recipes", or under it.</summary>
    private bool IsOwnAddress(string path) =>
        string.Equals(path, AddressRoot, StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(AddressRoot + "/", StringComparison.OrdinalIgnoreCase);

    protected override void Dispose(bool disposing)
    {
        _isGone = true;
        base.Dispose(disposing);
    }
}
