using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// RecordViewBase gives a record view's tabs an address each: the record in the address opens once the view's load is back,
/// a later address (Back, Forward, a link) opens its record there and then, and the tab showing goes into the address, a
/// new record's by the tab's own number, so Back returns to the one before. A record that's gone is looked for by a load,
/// then leaves the address to the tab showing.
/// </summary>
public class RecordViewBaseTests
{
    private sealed class Thing(ILogger logger) : ScreenState(logger), ITabForm, IDisposable
    {
        public int RecordId
        {
            get;
            set => RaiseAndSetIfChanged(ref field, value);
        }

        public string TabTitle => $"Thing {RecordId}";

        /// <summary>Holds the record <paramref name="id"/> once it's <paramref name="read"/>, as SMS's Customers' does; the one before if that fails.</summary>
        public void Read(int id, Task read) => _ = Work.RunAsync(async () =>
        {
            try
            {
                await read;
                RecordId = id;
            }
            catch (System.IO.IOException)
            {
                // As a load that fails: said on the form, which stays as it was.
            }
        });

        /// <summary>The record a new one with unsaved changes becomes, once they're asked about; none, unless a test says so.</summary>
        public int? SavesAs { get; set; }

        public bool HasUnsavedChanges => SavesAs is not null;

        public Task<bool> ResolveUnsavedChangesAsync(bool revert)
        {
            (RecordId, SavesAs) = (SavesAs ?? RecordId, null);
            return Task.FromResult(true);
        }

        public void FollowOwnSaveOf(IEnumerable<int> ids)
        {
        }

        public void Dispose()
        {
        }
    }

    private sealed class Things : RecordViewState<Thing, object>
    {
        private readonly ILogger _logger;

        public Things(ILogger logger)
            : base(logger)
        {
            _logger = logger;
            Show(AddTab(isPreview: true));
        }

        public List<int> OpenedOnLoad { get; } = [];

        // The page runs no load, so a record it asked for on opening is waited for until another address opens one.
        public override bool IsOpeningRecord => _isWaiting;

        private bool _isWaiting;

        public int Loads { get; private set; }

        public override ScreenCommand LoadCommand => field ??= ScreenCommand.Of(() => Loads++);

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Thing NewForm() => new(_logger);

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id)
        {
            _isWaiting = false;
            OpenInTab(id, keep: false, form => form.RecordId = id);
        }

        public override void OpenRecordOnLoad(int id)
        {
            _isWaiting = true;
            OpenedOnLoad.Add(id);
        }

        public void OpenKept(int id) => OpenInTab(id, keep: true, form => form.RecordId = id);
    }

    private sealed class ThingsPage : RecordViewBase<Things, Thing>
    {
        protected override ScreenCommand? LoadCommand => null;

        protected override string AddressRoot => "things";

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "things");
    }

    /// <summary>A view whose list holds what its load last read (<see cref="Stored"/>), as the apps' views do.</summary>
    private sealed class Shelf(ILogger logger) : RecordViewState<Thing, object>(logger)
    {
        private readonly ILogger _logger = logger;
        private List<int> _list = [];

        public List<int> Stored { get; } = [1, 2];

        public bool LoadFails { get; set; }

        /// <summary>What a load waits for once it has read the list; nothing, unless a test holds it up.</summary>
        public Task Merging { get; set; } = Task.CompletedTask;

        public int LoadsStarted { get; private set; }

        /// <summary>The loads that ended with their list merged, none that failed.</summary>
        public int LoadsMerged { get; private set; }

        /// <summary>A record the load opens itself, as TinapayanBMS's Plan does its kept table.</summary>
        public int? KeptByTheView { get; set; }

        public override ScreenCommand LoadCommand => field ??= new ScreenCommand(async () =>
        {
            LoadsStarted++;
            List<int> read = [.. Stored];
            await Merging;
            if (LoadFails)
            {
                return;
            }

            _list = read;
            if (KeptByTheView is { } kept)
            {
                OpenInTab(kept, keep: true, form => form.RecordId = kept);
            }

            OpenRecordWaiting();
            LoadsMerged++;
        });

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Thing NewForm() => new(_logger);

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id)
        {
            RecordToOpen = null;
            if (_list.Contains(id))
            {
                Pick(id);
            }
            else
            {
                RecordToOpen = id;
            }
        }

        /// <summary>What a form waits for before it holds the record it's given; nothing, unless a test holds it up.</summary>
        public Task ReadingRecord { get; set; } = Task.CompletedTask;

        public void Pick(int id, bool keep = false) => OpenInTab(id, keep, form => form.Read(id, ReadingRecord));

        public void StartNew() => OpenDraft(form => form.RecordId = 0);
    }

    private sealed class ShelfPage : RecordViewBase<Shelf, Thing>
    {
        protected override ScreenCommand? LoadCommand => State?.LoadCommand;

        protected override string AddressRoot => "shelf";

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "shelf");
    }

    private static (IRenderedComponent<ShelfPage> Page, Shelf Shelf, NavigationManager Navigation) RenderShelf(BunitContext context, int id, Action<Shelf>? before = null)
    {
        context.Services.AddScoped<Shelf>();
        var shelf = context.Services.GetRequiredService<Shelf>();
        before?.Invoke(shelf);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo($"shelf/{id}");
        return (context.Render<ShelfPage>(parameters => parameters.Add(p => p.Id, id)), shelf, navigation);
    }

    // The window's Back, Forward or a link: the address first, then the page given what it names.
    private static void GoTo(IRenderedComponent<ShelfPage> page, NavigationManager navigation, int id)
    {
        navigation.NavigateTo($"shelf/{id}");
        page.Render(parameters => parameters.Add(p => p.Id, id));
    }

    private sealed class WebViewClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public void Pass(TimeSpan time) => _now += time.Ticks;
    }

    /// <summary>
    /// The window's addresses as the web view has them: a move is made later, once its page answers (<see cref="AnswerNext"/>),
    /// and the address is the old one until then. bUnit's own makes each at once.
    /// </summary>
    private sealed class WebViewNavigation : NavigationManager
    {
        private readonly Queue<(string Path, bool Replace)> _asked = new();
        private readonly List<string> _history;
        private int _at;

        public WebViewNavigation(string path)
        {
            _history = [path];
            Initialize("http://localhost/", "http://localhost/" + path);
        }

        public IReadOnlyList<string> History => _history;

        /// <summary>A move is asked for and not made yet.</summary>
        public bool IsAsked => _asked.Count > 0;

        public IRenderedComponent<ShelfPage>? Page { get; set; }

        public WebViewClock Clock { get; } = new();

        /// <summary>A move asked for is never made, and nothing says so.</summary>
        public bool Refuses { get; set; }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            if (!Refuses)
            {
                _asked.Enqueue((uri, options.ReplaceHistoryEntry));
            }
        }

        /// <summary>The page makes the next move asked for.</summary>
        public void AnswerNext()
        {
            var (path, replace) = _asked.Dequeue();
            if (!replace)
            {
                _history.RemoveRange(++_at, _history.Count - _at);
                _history.Add(path);
            }

            _history[_at] = path;
            Give();
        }

        /// <summary>Waits for the page to follow what has changed so far: it does on its dispatcher's next turn.</summary>
        public Task FollowedAsync() => Page!.InvokeAsync(() => { });

        /// <summary>The page makes every move asked for, and any those lead to: a few at most, or it never settles.</summary>
        public async Task AnswerAsync()
        {
            await FollowedAsync();
            for (var moves = 0; _asked.Count > 0; moves++)
            {
                moves.Should().BeLessThan(10, "the address settles");
                AnswerNext();
                await FollowedAsync();
            }
        }

        public Task BackAsync()
        {
            _at--;
            Give();
            return AnswerAsync();
        }

        // The router's part: the page is given what its address names.
        private void Give()
        {
            Uri = "http://localhost/" + _history[_at];
            NotifyLocationChanged(isInterceptedLink: false);
            var name = _history[_at].Split('/');
            Page!.Render(parameters => parameters
                .Add(p => p.Id, name.Length == 2 ? int.Parse(name[1], System.Globalization.CultureInfo.InvariantCulture) : null)
                .Add(p => p.Number, name.Length == 3 ? int.Parse(name[2], System.Globalization.CultureInfo.InvariantCulture) : null));
        }
    }

    private static async Task<(IRenderedComponent<ShelfPage> Page, Shelf Shelf, WebViewNavigation Navigation)> RenderInWebViewAsync(BunitContext context)
    {
        var navigation = new WebViewNavigation("shelf/1");
        context.Services.AddScoped<Shelf>();
        context.Services.AddSingleton<NavigationManager>(navigation);
        context.Services.AddSingleton<TimeProvider>(navigation.Clock);
        navigation.Page = context.Render<ShelfPage>(parameters => parameters.Add(p => p.Id, 1));
        await navigation.AnswerAsync();
        return (navigation.Page, context.Services.GetRequiredService<Shelf>(), navigation);
    }

    private static (IRenderedComponent<ThingsPage> Page, Things Things, NavigationManager Navigation) Render(BunitContext context, int? id)
    {
        context.Services.AddScoped<Things>();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(id is { } at ? $"things/{at}" : "things");
        var page = context.Render<ThingsPage>(parameters => parameters.Add(p => p.Id, id));
        return (page, context.Services.GetRequiredService<Things>(), navigation);
    }

    [Test]
    public async Task The_record_in_the_address_opens_once_the_load_is_back_and_only_once()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, 13);

        // Given the same address again, as the page is once its load is back: nothing more.
        page.Render(parameters => parameters.Add(p => p.Id, 13));

        things.OpenedOnLoad.Should().Equal(13);
        things.Tabs.All.Should().ContainSingle().Which.Form.RecordId.Should().Be(0, "the load opens it, not the address itself");
    }

    // What Settings changed (a unit, a role, a default) reaches the view and its tabs, which it was open over.
    [Test]
    public async Task Settings_closing_over_the_view_loads_it_again_once()
    {
        await using var context = AppServices.NewContext();
        var (_, things, _) = Render(context, null);
        var settings = context.Services.GetRequiredService<TestSettings>();

        await settings.CloseAsync();

        things.Loads.Should().Be(1);
    }

    [Test]
    public async Task A_view_left_is_not_loaded_when_Settings_closes()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, null);
        var settings = context.Services.GetRequiredService<TestSettings>();
        await page.InvokeAsync(page.Instance.Dispose);

        await settings.CloseAsync();

        things.Loads.Should().Be(0);
    }

    [Test]
    public async Task A_later_address_opens_its_record_there_and_then_in_the_preview_tab()
    {
        await using var context = AppServices.NewContext();
        var (page, things, _) = Render(context, 13);

        page.Render(parameters => parameters.Add(p => p.Id, 26));

        things.Form!.RecordId.Should().Be(26);
        things.Tabs.All.Should().ContainSingle().Which.IsPreview.Should().BeTrue();
    }

    [Test]
    public async Task The_tab_showing_goes_into_the_address_a_new_records_by_its_number()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);
        var blank = things.Tabs.Active!;
        navigation.Uri.Should().EndWith($"/things/new/{blank.Number}", "the view's bare address takes its tab's");

        await page.InvokeAsync(() => things.OpenKept(26));
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/things/26"));

        await page.InvokeAsync(() => things.Show(things.Tabs.All.Single(tab => tab.Form.RecordId == 0)));
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith($"/things/new/{blank.Number}"));
    }

    // A link, Back or the activity bar has left the view while its tabs still change (a load running, a pick's details read):
    // the window stays where it went, not back on the view.
    [Test]
    public async Task A_tab_changing_once_the_address_is_another_views_leaves_the_address_alone()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);

        navigation.NavigateTo("elsewhere/4");
        await page.InvokeAsync(() => things.OpenKept(26));
        await page.InvokeAsync(() => things.Form!.RecordId = 27);

        navigation.Uri.Should().EndWith("/elsewhere/4");
    }

    // It went on being waited for after the load, and the address followed no record picked from then on.
    [Test]
    public async Task A_view_opened_on_a_record_thats_gone_takes_its_own_address_and_follows_the_next_pick()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 99);

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf"));
        shelf.Tabs.All.Should().BeEmpty();

        await page.InvokeAsync(() => shelf.Pick(2));

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
    }

    [Test]
    public async Task Back_to_a_record_thats_gone_leaves_the_address_to_the_tab_showing()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);

        GoTo(page, navigation, 99);

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/1"));
        shelf.IsOpeningRecord.Should().BeFalse();
        shelf.Form!.RecordId.Should().Be(1);
    }

    [Test]
    public async Task A_link_to_a_record_added_since_reads_the_list_again_and_opens_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.Stored.Add(3);

        GoTo(page, navigation, 3);

        await page.EventuallyAsync(() => shelf.Form!.RecordId.Should().Be(3));
        navigation.Uri.Should().EndWith("/shelf/3");
    }

    // The load that failed can't tell whether the record is there: the next one opens it, unless another is picked first.
    [Test]
    public async Task After_a_load_that_failed_the_record_is_still_waited_for_until_another_is_picked()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.LoadFails = true;
        GoTo(page, navigation, 99);
        shelf.IsOpeningRecord.Should().BeTrue();
        navigation.Uri.Should().EndWith("/shelf/99");

        await page.InvokeAsync(() => shelf.Pick(2));

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
    }

    // Nothing else changes: the tab picked is the one showing already.
    [Test]
    public async Task After_a_load_that_failed_picking_the_record_showing_takes_the_address_back_to_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.LoadFails = true;
        GoTo(page, navigation, 99);

        await page.InvokeAsync(() => shelf.Pick(1));

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/1"));
    }

    [Test]
    public async Task After_a_load_that_failed_closing_the_tab_showing_leaves_the_address_to_the_next()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        shelf.LoadFails = true;
        GoTo(page, navigation, 99);

        await page.InvokeAsync(() => shelf.CloseTabAsync(shelf.Tabs.Active!));

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf"));
    }

    [Test]
    public async Task A_record_picked_while_a_linked_one_is_looked_for_stays_shown_once_the_load_is_back()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var reading = new TaskCompletionSource();
        await page.InvokeAsync(() =>
        {
            shelf.Stored.Add(3);
            shelf.Merging = reading.Task;
        });
        GoTo(page, navigation, 3);

        await page.InvokeAsync(() => shelf.Pick(2));
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
        GoTo(page, navigation, 2);
        await page.InvokeAsync(reading.SetResult);

        await page.EventuallyAsync(() => shelf.LoadCommand.IsRunning.Should().BeFalse());
        shelf.Form!.RecordId.Should().Be(2);
        navigation.Uri.Should().EndWith("/shelf/2");
    }

    // TinapayanMMS's window goes to a tab with changes to ask about it, and its No can come before the view it opened has loaded.
    [Test]
    public async Task A_record_closed_while_the_load_that_was_to_open_it_runs_stays_closed()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var reading = new TaskCompletionSource();
        await page.InvokeAsync(() => shelf.Pick(2, keep: true));
        var loading = page.InvokeAsync(() =>
        {
            shelf.OpenRecordOnLoad(2);
            shelf.Merging = reading.Task;
            return shelf.LoadCommand.ExecuteAsync();
        });

        await page.InvokeAsync(() => shelf.CloseTabAsync(shelf.Tabs.Holding(2)!));
        reading.SetResult();
        await loading;

        shelf.Tabs.Holding(2).Should().BeNull();
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/1"));
    }

    // TinapayanBMS's Plan opens the table this PC kept as it first loads.
    [Test]
    public async Task A_tab_the_load_opens_itself_leaves_the_record_in_the_address_to_open_after_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 2, shelf => shelf.KeptByTheView = 1);

        await page.EventuallyAsync(() => shelf.Form!.RecordId.Should().Be(2));
        shelf.Tabs.All.Select(tab => tab.Form.RecordId).Should().Equal(1, 2);
        navigation.Uri.Should().EndWith("/shelf/2");
    }

    [Test]
    public async Task A_new_records_address_drops_the_record_a_failed_load_left_waiting()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var number = shelf.Tabs.Active!.Number;
        shelf.LoadFails = true;
        shelf.Stored.Add(3);
        GoTo(page, navigation, 3);
        shelf.LoadFails = false;

        navigation.NavigateTo($"shelf/new/{number}");
        page.Render(parameters => parameters.Add(p => p.Id, null).Add(p => p.Number, number));
        await page.InvokeAsync(() => shelf.LoadCommand.ExecuteAsync());

        shelf.Form!.RecordId.Should().Be(1, "record 3 was asked for before it");
        navigation.Uri.Should().EndWith("/shelf/1");
    }

    // The load running when the link is followed read the list before the record was added.
    [Test]
    public async Task A_record_one_load_finds_gone_is_given_up_when_the_other_fails()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var (failing, looking) = (new TaskCompletionSource(), new TaskCompletionSource());
        var (started, merged) = (shelf.LoadsStarted, shelf.LoadsMerged);
        var loading = page.InvokeAsync(() =>
        {
            shelf.Merging = failing.Task;
            var load = shelf.LoadCommand.ExecuteAsync();
            shelf.Merging = looking.Task;
            return load;
        });
        GoTo(page, navigation, 99);
        await page.EventuallyAsync(() => shelf.LoadsStarted.Should().Be(started + 2));

        looking.SetResult();
        await page.EventuallyAsync(() => shelf.LoadsMerged.Should().Be(merged + 1));
        shelf.IsOpeningRecord.Should().BeTrue("the other load is still to say");
        await page.InvokeAsync(() => { shelf.LoadFails = true; });
        failing.SetResult();
        await loading;

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/1"));
        shelf.IsOpeningRecord.Should().BeFalse();
    }

    [Test]
    public async Task A_link_followed_while_an_older_load_runs_opens_the_record_the_newer_one_reads()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        var (older, newer) = (new TaskCompletionSource(), new TaskCompletionSource());
        var loading = page.InvokeAsync(() =>
        {
            shelf.Merging = older.Task;
            var load = shelf.LoadCommand.ExecuteAsync();
            shelf.Stored.Add(3);
            shelf.Merging = newer.Task;
            return load;
        });
        GoTo(page, navigation, 3);

        older.SetResult();
        await loading;
        navigation.Uri.Should().EndWith("/shelf/3", "the newer load is still to say");
        newer.SetResult();

        await page.EventuallyAsync(() => shelf.Form!.RecordId.Should().Be(3));
        navigation.Uri.Should().EndWith("/shelf/3");
    }

    // Each change of the tab before the web view answered added the record again, so Back stayed on it.
    [Test]
    public async Task A_record_picked_is_in_the_history_once_and_Back_returns_to_the_one_before()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);

        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.FollowedAsync();
        await page.InvokeAsync(() => shelf.Keep(shelf.Tabs.Active!));
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", "shelf/2");

        await navigation.BackAsync();

        shelf.Form!.RecordId.Should().Be(1);
        navigation.History.Should().Equal("shelf/1", "shelf/2");
    }

    // The first one's address comes back to a page that shows the second already.
    [Test]
    public async Task Two_records_picked_before_the_web_view_answers_leave_the_second_showing_and_both_in_the_history()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        shelf.Stored.Add(3);
        await page.InvokeAsync(() => shelf.LoadCommand.ExecuteAsync());

        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.FollowedAsync();
        await page.InvokeAsync(() => shelf.Pick(3));
        await navigation.FollowedAsync();
        navigation.AnswerNext();
        shelf.Form!.RecordId.Should().Be(3);
        await navigation.AnswerAsync();

        shelf.Form!.RecordId.Should().Be(3);
        navigation.History.Should().Equal("shelf/1", "shelf/2", "shelf/3");

        await navigation.BackAsync();
        shelf.Form!.RecordId.Should().Be(2);
        await navigation.BackAsync();
        shelf.Form!.RecordId.Should().Be(1);
    }

    // The tab is added before it's shown, so the one before was still showing as the address followed.
    [Test]
    public async Task A_record_opened_in_a_tab_of_its_own_adds_only_itself_to_the_history()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        await page.InvokeAsync(() => shelf.Keep(shelf.Tabs.Active!));

        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.AnswerAsync();
        await navigation.BackAsync();
        await page.InvokeAsync(() => shelf.CloseTabAsync(shelf.Tabs.Holding(1)!));
        await navigation.AnswerAsync();

        navigation.History.Should().Equal("shelf/1", "shelf/2");
        shelf.Form!.RecordId.Should().Be(2);
    }

    // Refused with nothing to say so: it would hold the address for good.
    [Test]
    public async Task A_move_thats_refused_is_made_again_at_the_next_change_and_Back_still_opens_its_record()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        navigation.Refuses = true;
        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.AnswerAsync();
        navigation.Refuses = false;
        navigation.Clock.Pass(TimeSpan.FromSeconds(3));

        await page.InvokeAsync(() => shelf.Keep(shelf.Tabs.Active!));
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", "shelf/2");

        await navigation.BackAsync();
        shelf.Form!.RecordId.Should().Be(1);
    }

    // A locked window refuses a move: the address stayed behind the tab once it was unlocked.
    [Test]
    public async Task A_tab_changing_while_the_window_is_locked_goes_into_the_address_once_it_isnt()
    {
        var appLock = new AppLock(TimeProvider.System);
        appLock.Unlock();
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(appLock);
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        appLock.Lock();

        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.FollowedAsync();
        navigation.IsAsked.Should().BeFalse();

        appLock.Unlock();
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", "shelf/2");
    }

    [Test]
    public async Task A_new_record_saved_as_the_window_locks_takes_its_addresss_place()
    {
        var appLock = new AppLock(TimeProvider.System);
        appLock.Unlock();
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(appLock);
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        await page.InvokeAsync(shelf.StartNew);
        await navigation.AnswerAsync();
        appLock.Lock();

        await page.InvokeAsync(() => shelf.Form!.RecordId = 5);
        await navigation.FollowedAsync();
        appLock.Unlock();
        await navigation.AnswerAsync();

        navigation.History.Should().Equal("shelf/1", "shelf/5");
    }

    // A move closed Settings, or had it ask about its changes, for a record whose read ended under it.
    [Test]
    public async Task A_tab_changing_under_Settings_goes_into_the_address_once_it_has_closed()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        var settings = context.Services.GetRequiredService<TestSettings>();
        await page.InvokeAsync(settings.Open);

        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.FollowedAsync();
        navigation.IsAsked.Should().BeFalse();

        await page.InvokeAsync(settings.CloseAsync);
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", "shelf/2");
    }

    // Every tab closed, a link to a record added on another PC, and a click in the list while it's looked for.
    [Test]
    public async Task A_record_picked_with_no_tab_open_stays_when_the_load_finds_the_linked_one()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = RenderShelf(context, 1);
        await page.InvokeAsync(() => shelf.CloseTabAsync(shelf.Tabs.Active!));
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf"));
        var reading = new TaskCompletionSource();
        await page.InvokeAsync(() =>
        {
            shelf.Stored.Add(3);
            shelf.Merging = reading.Task;
        });
        GoTo(page, navigation, 3);

        await page.InvokeAsync(() => shelf.Pick(2));
        await page.InvokeAsync(reading.SetResult);

        await page.EventuallyAsync(() => shelf.LoadCommand.IsRunning.Should().BeFalse());
        shelf.Form!.RecordId.Should().Be(2);
        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/shelf/2"));
    }

    // SMS's Customers and Sales Orders and BMS's Orders say which record they hold only once it's read.
    [Test]
    public async Task A_record_double_clicked_before_its_read_opens_in_one_tab()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        var reading = new TaskCompletionSource();

        await page.InvokeAsync(() =>
        {
            shelf.ReadingRecord = reading.Task;
            shelf.Pick(2);
            shelf.Pick(2, keep: true);
        });
        await page.InvokeAsync(reading.SetResult);
        await navigation.AnswerAsync();

        shelf.Tabs.All.Should().ContainSingle().Which.IsPreview.Should().BeFalse();
        shelf.Form!.RecordId.Should().Be(2);
        navigation.History.Should().Equal("shelf/1", "shelf/2");
    }

    [Test]
    public async Task A_record_that_couldnt_be_read_is_read_again_when_its_picked_again()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        await page.InvokeAsync(() =>
        {
            shelf.ReadingRecord = Task.FromException(new System.IO.IOException("The connection dropped."));
            shelf.Pick(2);
        });
        await page.EventuallyAsync(() => shelf.Tabs.Active!.RecordId.Should().Be(1, "its form still shows it"));
        await navigation.AnswerAsync();
        navigation.Uri.Should().EndWith("/shelf/1");

        await page.InvokeAsync(() =>
        {
            shelf.ReadingRecord = Task.CompletedTask;
            shelf.Pick(2);
        });
        await navigation.AnswerAsync();

        shelf.Form!.RecordId.Should().Be(2);
        navigation.Uri.Should().EndWith("/shelf/2");
    }

    // Its address stayed in the history: Back came to it, failed to read it again and added to the history again.
    [Test]
    public async Task Back_gets_past_a_record_that_couldnt_be_read()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        var reading = new TaskCompletionSource();
        await page.InvokeAsync(() =>
        {
            shelf.Keep(shelf.Tabs.Active!);
            shelf.ReadingRecord = reading.Task;
            shelf.Pick(2);
        });
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", "shelf/2");

        await page.InvokeAsync(() => reading.SetException(new System.IO.IOException("The connection dropped.")));
        await page.EventuallyAsync(() => shelf.Tabs.Active!.IsOpening.Should().BeFalse());
        await navigation.AnswerAsync();
        navigation.History.Should().Equal("shelf/1", $"shelf/new/{shelf.Tabs.Active!.Number}");

        await navigation.BackAsync();
        shelf.Form!.RecordId.Should().Be(1);
        navigation.Uri.Should().EndWith("/shelf/1");
    }

    [Test]
    public async Task Back_to_a_record_still_being_read_keeps_the_history()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        await page.InvokeAsync(() => shelf.Pick(2));
        await navigation.AnswerAsync();
        var reading = new TaskCompletionSource();
        await page.InvokeAsync(() => { shelf.ReadingRecord = reading.Task; });

        await navigation.BackAsync();
        await page.InvokeAsync(reading.SetResult);
        await navigation.AnswerAsync();

        shelf.Form!.RecordId.Should().Be(1);
        navigation.History.Should().Equal("shelf/1", "shelf/2");
    }

    // A new record's address gives way to its saved one's, asked for before the web view answered the first.
    [Test]
    public async Task A_new_record_saved_takes_its_own_addresss_place_in_the_history()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);

        await page.InvokeAsync(shelf.StartNew);
        await navigation.FollowedAsync();
        await page.InvokeAsync(() => shelf.Form!.RecordId = 7);
        await navigation.AnswerAsync();

        navigation.History.Should().Equal("shelf/1", "shelf/7");
    }

    // Saved and gone from its form in one turn, it never had an address.
    [Test]
    public async Task A_new_record_saved_as_another_takes_its_form_is_in_the_history_before_it()
    {
        await using var context = AppServices.NewContext();
        var (page, shelf, navigation) = await RenderInWebViewAsync(context);
        shelf.OpensInPlace = true;
        await page.InvokeAsync(shelf.StartNew);
        await navigation.AnswerAsync();
        shelf.Form!.SavesAs = 7;

        await page.InvokeAsync(() =>
        {
            shelf.Pick(2);
            return shelf.WhenIdleAsync();
        });
        await navigation.AnswerAsync();

        shelf.Form!.RecordId.Should().Be(2);
        navigation.History.Should().Equal("shelf/1", "shelf/7", "shelf/2");
    }

    [Test]
    public async Task With_every_tab_closed_the_address_is_the_views_own()
    {
        await using var context = AppServices.NewContext();
        var (page, things, navigation) = Render(context, null);

        await page.InvokeAsync(() => things.CloseTabAsync(things.Tabs.Active!));

        await page.EventuallyAsync(() => navigation.Uri.Should().EndWith("/things"));
        things.Form.Should().BeNull();
    }
}
