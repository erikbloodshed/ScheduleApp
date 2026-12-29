using System.Collections.ObjectModel;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Components;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// ScreenBase: a screen draws itself again when its state, one of its lists or one of its commands changes, and
/// once for however many of them change together, as they do in a load.
/// </summary>
public class ScreenBaseTests
{
    private sealed class Lines : ScreenState
    {
        private string _name = "";

        public Lines(ILogger logger)
            : base(logger)
        {
            SaveCommand = ScreenCommand.Of(() => { }, () => _canSave);
            PrintCommand = new ScreenCommand(() => PrintDone.Task);
            History = new UndoHistory<string>(() => _note, (before, after) => before == after, () => true, (settled, now) => settled == now);
        }

        public string Name
        {
            get => _name;
            set => RaiseAndSetIfChanged(ref _name, value);
        }

        public ObservableCollection<int> Rows { get; } = [];

        public TableRows<int> Table { get; } = [];

        private bool _canSave;

        /// <summary>Lets Save run, saying so through the command alone, as a command whose test changed does.</summary>
        public void AllowSave()
        {
            _canSave = true;
            SaveCommand.Refresh();
        }

        public ScreenCommand SaveCommand { get; }

        /// <summary>What ends a Print run.</summary>
        public TaskCompletionSource PrintDone { get; } = new();

        /// <summary>One of the app's own commands, which can't run while it runs.</summary>
        public ScreenCommand PrintCommand { get; }

        /// <summary>A part, as a tab's is, with a command of its own.</summary>
        public TestScreenPart Part { get; } = new();

        private string _note = "";

        /// <summary>A part of a type the apps share, as a form's undo history is.</summary>
        public UndoHistory<string> History { get; }

        /// <summary>One undo step, saying so through the history alone.</summary>
        public void TakeAStep()
        {
            History.Begin();
            _note += "x";
            History.End();
        }
    }

    /// <summary>
    /// A screen that shows its state's name, rows, table and whether Save can run, and whether its part's command can,
    /// and counts its drawings.
    /// </summary>
    private sealed class LinesScreen : ScreenBase<Lines>
    {
        public int Drawings { get; private set; }

        protected override ScreenCommand? LoadCommand => null;

        public Task DrawNowAsync() => RedrawNowAsync();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            Drawings++;
            builder.OpenElement(0, "p");
            builder.AddContent(1, $"{State!.Name}|{State.Rows.Count}|{State.SaveCommand.CanExecute()}");
            builder.CloseElement();
            builder.OpenElement(2, "span");
            builder.AddContent(3, string.Join(",", State.Table));
            builder.CloseElement();
            builder.OpenElement(4, "em");
            builder.AddContent(5, State.Part.RemoveCommand.CanExecute());
            builder.CloseElement();
            builder.OpenElement(6, "b");
            builder.AddContent(7, State.PrintCommand.CanExecute());
            builder.CloseElement();
            builder.OpenElement(8, "i");
            builder.AddContent(9, State.History.CanUndo);
            builder.CloseElement();
        }
    }

    /// <summary>A screen state with worked-out properties, which count how often they're read.</summary>
    private sealed class WorkedOut(ILogger logger) : ScreenState(logger)
    {
        public int Reads { get; private set; }

        public ObservableCollection<int> Rows { get; } = [];

        public string Caption => $"{++Reads} read";

        public IReadOnlyList<int> Picked => [.. Rows.Where(_ => ++Reads > 0)];
    }

    /// <summary>A screen that shows only its state's rows.</summary>
    private sealed class WorkedOutScreen : ScreenBase<WorkedOut>
    {
        protected override ScreenCommand? LoadCommand => null;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, State!.Rows.Count);
            builder.CloseElement();
        }
    }

    [Test]
    public async Task Finding_what_to_watch_reads_no_worked_out_property_and_still_watches_the_lists()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddScoped<WorkedOut>();
        var screen = context.Render<WorkedOutScreen>();
        var state = context.Services.GetRequiredService<WorkedOut>();

        await screen.InvokeAsync(() => state.Rows.Add(1));

        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("1"));
        state.Reads.Should().Be(0);
    }

    [Test]
    public async Task A_screen_left_takes_its_red_notice_with_it()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);
        List<(NoticeKind Kind, string? Message)> shown = [];
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => shown.Add((kind, message));

        await screen.InvokeAsync(() => ((IScreenPartHost)state).ShowError("That name is already in use."));
        shown.Should().Equal((NoticeKind.Error, "That name is already in use."));

        await context.DisposeComponentsAsync();

        shown.Should().Equal((NoticeKind.Error, "That name is already in use."), (NoticeKind.Error, null));
    }

    [Test]
    public async Task A_screen_left_with_nothing_to_say_leaves_the_notices_alone()
    {
        await using var context = AppServices.NewContext();
        var (screen, _) = await RenderAsync(context);
        List<(NoticeKind Kind, string? Message)> shown = [];
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => shown.Add((kind, message));

        await context.DisposeComponentsAsync();

        shown.Should().BeEmpty("what's showing may be the next screen's");
    }

    private static async Task<(IRenderedComponent<LinesScreen> Screen, Lines State)> RenderAsync(BunitContext context)
    {
        context.Services.AddScoped<Lines>();
        var screen = context.Render<LinesScreen>();

        // The screen's first drawings settle.
        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("|0|False"));
        return (screen, context.Services.GetRequiredService<Lines>());
    }

    [Test]
    public async Task A_load_that_changes_hundreds_of_things_is_drawn_once()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);
        var before = screen.Instance.Drawings;

        await screen.InvokeAsync(() =>
        {
            for (var i = 1; i <= 200; i++)
            {
                state.Name = $"Product {i}";
                state.Rows.Add(i);
            }
        });

        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("Product 200|200|False"));
        (screen.Instance.Drawings - before).Should().Be(1);
    }

    [Test]
    public async Task A_list_changing_alone_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);

        await screen.InvokeAsync(() => state.Rows.Add(1));

        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("|1|False"));
    }

    [Test]
    public async Task A_table_replaced_in_one_go_redraws_the_screen_once()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);
        var before = screen.Instance.Drawings;

        await screen.InvokeAsync(() => state.Table.ReplaceWith([3, 1, 2]));

        await screen.WaitForAssertionAsync(() => screen.Find("span").TextContent.Should().Be("3,1,2"));
        (screen.Instance.Drawings - before).Should().Be(1);
    }

    [Test]
    public async Task A_command_becoming_able_to_run_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);

        await screen.InvokeAsync(state.AllowSave);

        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("|0|True"));
    }

    [Test]
    public async Task A_screen_command_starting_and_ending_a_run_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);
        screen.Find("b").TextContent.Should().Be("True");

        var printing = Task.CompletedTask;
        await screen.InvokeAsync(() => { printing = state.PrintCommand.ExecuteAsync(); });
        await screen.WaitForAssertionAsync(() => screen.Find("b").TextContent.Should().Be("False"));

        await screen.InvokeAsync(state.PrintDone.SetResult);
        await printing;
        await screen.WaitForAssertionAsync(() => screen.Find("b").TextContent.Should().Be("True"));
    }

    // A part's commands are its own (the Products screen's Packaging tab's Remove Line, say), so the screen watches them
    // as it watches its state's: a button bound to one goes on and off with nothing on the screen state itself changing.
    [Test]
    public async Task A_command_of_a_part_becoming_able_to_run_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);

        await screen.InvokeAsync(state.Part.AllowRemove);

        await screen.WaitForAssertionAsync(() => screen.Find("em").TextContent.Should().Be("True"));
    }

    [Test]
    public async Task A_part_of_a_shared_type_changing_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);

        await screen.InvokeAsync(state.TakeAStep);

        await screen.WaitForAssertionAsync(() => screen.Find("i").TextContent.Should().Be("True"));
    }

    [Test]
    public async Task A_change_from_another_thread_redraws_the_screen()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);

        await Task.Run(() => state.Name = "Cheese Roll");

        await screen.WaitForAssertionAsync(() => screen.Find("p").TextContent.Should().Be("Cheese Roll|0|False"));
    }

    [Test]
    public async Task A_screen_drawn_at_once_isnt_drawn_again_for_the_same_changes()
    {
        await using var context = AppServices.NewContext();
        var (screen, state) = await RenderAsync(context);
        var before = screen.Instance.Drawings;

        // What undo does: the changes, then the drawing, before the browser is told it's done.
        var drawnAtOnce = 0;
        await screen.InvokeAsync(async () =>
        {
            state.Name = "Cheese Roll";
            state.Rows.Add(1);
            await screen.Instance.DrawNowAsync();
            drawnAtOnce = screen.Instance.Drawings - before;
        });

        // A turn of the dispatcher later, when the redraw those changes queued would have been drawn.
        await screen.InvokeAsync(async () => await Task.Yield());

        drawnAtOnce.Should().Be(1);
        screen.Find("p").TextContent.Should().Be("Cheese Roll|1|False");
        (screen.Instance.Drawings - before).Should().Be(1);
    }

    /// <summary>A screen whose loads end when the test says, one at a time.</summary>
    private sealed class Loading : ScreenState
    {
        public Loading(ILogger logger)
            : base(logger)
        {
            LoadCommand = new ScreenCommand(async () =>
            {
                Loads++;
                Running++;
                MostAtOnce = Math.Max(MostAtOnce, Running);
                if (Loads == 3)
                {
                    ThirdLoad.TrySetResult();
                }

                await _done.Task;
                Running--;
            });
        }

        private TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ScreenCommand LoadCommand { get; }

        public int Loads { get; private set; }

        public int Running { get; private set; }

        public int MostAtOnce { get; private set; }

        /// <summary>Done as the third load starts, which nothing on the screen shows while the second still runs.</summary>
        public TaskCompletionSource ThirdLoad { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Ends the load that runs; the next one waits again.</summary>
        public void EndLoad()
        {
            var done = _done;
            _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
            done.SetResult();
        }
    }

    private sealed class LoadingScreen : ScreenBase<Loading>
    {
        public TimeSpan Turn { get; set; } = TimeSpan.FromSeconds(30);

        protected override TimeSpan LongestTurn => Turn;

        protected override ScreenCommand LoadCommand => State!.LoadCommand;

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "x");
    }

    /// <summary>News a test gives the screen showing.</summary>
    private sealed class News : IScreenReloads
    {
        public Action Reload { get; private set; } = () => { };

        // Kept once let go of: news already on its way as the screen is left.
        public IDisposable Watch(object screen, Action reload)
        {
            Reload = reload;
            return new MemoryStream();
        }
    }

    [Test]
    public async Task News_that_comes_while_the_screen_loads_for_some_loads_it_once_more_after_it()
    {
        await using var context = AppServices.NewContext();
        var news = new News();
        context.Services.AddSingleton<IScreenReloads>(news);
        context.Services.AddScoped<Loading>();
        var screen = context.Render<LoadingScreen>();
        var state = context.Services.GetRequiredService<Loading>();
        await screen.InvokeAsync(state.EndLoad);
        await screen.WaitForAssertionAsync(() => (state.Loads, state.Running).Should().Be((1, 0)));

        news.Reload();
        await screen.WaitForAssertionAsync(() => state.Loads.Should().Be(2));
        news.Reload();
        news.Reload();
        news.Reload();
        await screen.InvokeAsync(() => state.Loads.Should().Be(2, "one runs"));
        await screen.InvokeAsync(state.EndLoad);
        await screen.WaitForAssertionAsync(() => (state.Loads, state.Running).Should().Be((3, 1)));
        await screen.InvokeAsync(state.EndLoad);
        await screen.WaitForAssertionAsync(() => state.Running.Should().Be(0));
        (state.Loads, state.MostAtOnce).Should().Be((3, 1));

        news.Reload();
        await screen.WaitForAssertionAsync(() => (state.Loads, state.Running).Should().Be((4, 1), "the next news loads it as ever"));
    }

    [Test]
    public async Task News_waits_only_so_long_for_a_load_that_doesnt_end()
    {
        await using var context = AppServices.NewContext();
        var news = new News();
        context.Services.AddSingleton<IScreenReloads>(news);
        context.Services.AddScoped<Loading>();
        var screen = context.Render<LoadingScreen>();
        var state = context.Services.GetRequiredService<Loading>();
        await screen.InvokeAsync(state.EndLoad);
        await screen.WaitForAssertionAsync(() => (state.Loads, state.Running).Should().Be((1, 0)));
        screen.Instance.Turn = TimeSpan.FromMilliseconds(200);

        news.Reload();
        await screen.WaitForAssertionAsync(() => state.Loads.Should().Be(2));
        news.Reload();

        // The second is never ended: a third starts only once it's no longer waited for.
        await state.ThirdLoad.Task.WaitAsync(TimeSpan.FromSeconds(15));
        state.Loads.Should().Be(3);
    }

    [Test]
    public async Task A_screen_left_as_it_loads_doesnt_load_again_for_news_that_came_meanwhile()
    {
        await using var context = AppServices.NewContext();
        var news = new News();
        context.Services.AddSingleton<IScreenReloads>(news);
        context.Services.AddScoped<Loading>();
        var screen = context.Render<LoadingScreen>();
        var state = context.Services.GetRequiredService<Loading>();
        await screen.InvokeAsync(state.EndLoad);
        await screen.WaitForAssertionAsync(() => (state.Loads, state.Running).Should().Be((1, 0)));
        news.Reload();
        await screen.WaitForAssertionAsync(() => state.Loads.Should().Be(2));
        news.Reload();
        await context.Renderer.Dispatcher.InvokeAsync(() => state.Loads.Should().Be(2));

        await context.DisposeComponentsAsync();
        var ended = new TaskCompletionSource();
        state.LoadCommand.CanExecuteChanged += (_, _) => ended.TrySetResult();
        await context.Renderer.Dispatcher.InvokeAsync(state.EndLoad);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await context.Renderer.Dispatcher.InvokeAsync(async () => await Task.Yield());

        state.Loads.Should().Be(2);
    }

    [Test]
    public async Task A_screen_left_is_let_go_though_its_viewmodel_lives_on()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddScoped<Lines>();
        var state = context.Services.GetRequiredService<Lines>();

        // Checked as drawn, not waited for: bUnit's waits hold on to the component they wait on.
        var left = context.ShowAndLeave<LinesScreen>(whileShown: screen =>
            screen.Find("p").TextContent.Should().Be("|0|False"));

        // The screen state goes on changing once its screen has gone, as a load the screen started does.
        await context.Renderer.Dispatcher.InvokeAsync(() =>
        {
            state.Name = "Cheese Roll";
            state.Rows.Add(1);
            state.Table.ReplaceWith([1]);
            state.AllowSave();
            state.Part.AllowRemove();
        });

        left.IsCollected().Should().BeTrue("the screen state outlives every visit to its screen, and must hold on to none of them");
        GC.KeepAlive(state);
    }
}
