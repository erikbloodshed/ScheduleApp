using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using ScheduleApp.Components.Layout;
using ScheduleApp.Components.Pages.Settings;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Payroll;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Components.Tests.Layout;

/// <summary>MainMenu: the modules, the entries of the one showing, what each opens, and who sees which.</summary>
public class MainMenuTests
{
    private static string[] Modules(IRenderedComponent<MainMenu> menu) => [.. menu.FindAll(".main-menu-module").Select(m => m.TextContent.Trim())];

    private static string[] Entries(IRenderedComponent<MainMenu> menu) => [.. menu.FindAll(".main-menu-entry").Select(e => e.TextContent.Trim())];

    private static string Showing(IRenderedComponent<MainMenu> menu) => menu.Find(".main-menu-module.active").TextContent.Trim();

    private static async Task<IRenderedComponent<MainMenu>> OpenAsync(BunitContext context, string address = "schedule")
    {
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        var menu = context.Render<MainMenu>();
        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        return menu;
    }

    private static async Task ShowAsync(IRenderedComponent<MainMenu> menu, string module)
    {
        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == module).ClickAsync(new MouseEventArgs());
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be(module));
    }

    private static Task ChooseAsync(IRenderedComponent<MainMenu> menu, string entry) =>
        menu.FindAll(".main-menu-entry").Single(e => e.TextContent.Trim() == entry).ClickAsync(new MouseEventArgs());

    [Test]
    public async Task Closed_it_draws_nothing()
    {
        await using var context = AppServices.NewContext();

        context.Render<MainMenu>().Markup.Trim().Should().BeEmpty();
    }

    [Test]
    [Arguments("employees/42", "Employees", "Employee List")]
    [Arguments("attendance/manual-entries", "Attendance", "Manual Entries")]
    [Arguments("payroll", "Payroll", "Payroll")]
    public async Task It_opens_on_the_module_of_the_screen_showing_whose_entry_is_marked(string address, string module, string entry)
    {
        await using var context = AppServices.NewContext();

        var menu = await OpenAsync(context, address);

        Modules(menu).Should().Equal("General", "Schedule", "Employees", "Attendance", "Payroll", "Settings");
        Showing(menu).Should().Be(module);
        menu.FindAll(".main-menu-entry[aria-current='page']").Select(e => e.TextContent.Trim()).Should().Equal(entry);
    }

    [Test]
    public async Task An_entry_opens_its_screen_and_closes_the_Menu()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Attendance");

        await ChooseAsync(menu, "Punch Records");

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/attendance/punches");
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }

    [Test]
    public async Task A_page_of_Settings_opens_over_the_screen_showing()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "employees/42");
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "Attendance");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Attendance);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/employees/42");
    }

    [Test]
    public async Task New_Payroll_opens_its_steps_over_Payroll()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IEmployeeQueries>());
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Payroll");

        await ChooseAsync(menu, "New Payroll");

        context.Services.GetRequiredService<PayrollRunState>().IsOpen.Should().BeTrue();
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/payroll");
    }

    [Test]
    public async Task New_Employee_asks_about_the_one_being_typed_first()
    {
        await using var context = AppServices.NewContext();
        var employees = context.Services.GetRequiredService<EmployeesState>();
        var questions = context.Services.GetRequiredService<Confirmations>();
        employees.Form = employees.Form with { LastName = "Cruz" };
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Employees");

        var choosing = ChooseAsync(menu, "New Employee");
        await menu.WaitForAssertionAsync(() => questions.Question.Should().Be("Save changes to Cruz?"));
        questions.Answer(UnsavedChangesAnswer.Cancel);
        await choosing;
        employees.Form.LastName.Should().Be("Cruz");

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await ShowAsync(menu, "Employees");
        choosing = ChooseAsync(menu, "New Employee");
        await menu.WaitForAssertionAsync(() => questions.Question.Should().NotBeNull());
        questions.Answer(UnsavedChangesAnswer.DontSave);
        await choosing;
        employees.Form.LastName.Should().BeEmpty();
    }

    [Test]
    public async Task What_an_entry_does_waits_for_Settings_to_be_left()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IEmployeeQueries>());
        var run = context.Services.GetRequiredService<PayrollRunState>();
        var settings = context.Services.GetRequiredService<SettingsSections>();
        var questions = context.Services.GetRequiredService<Confirmations>();
        var form = new TypedPage();
        settings.Open();
        using var held = settings.Hold(form);
        var menu = await OpenAsync(context, "payroll");

        var choosing = ChooseAsync(menu, "New Payroll");
        questions.Question.Should().NotBeNull();
        questions.Answer(UnsavedChangesAnswer.Cancel);
        await choosing;
        (settings.IsOpen, run.IsOpen).Should().Be((true, false));

        await menu.InvokeAsync(menu.Instance.ToggleFromKeyAsync);
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().HaveCount(1));
        choosing = ChooseAsync(menu, "New Payroll");
        questions.Answer(UnsavedChangesAnswer.DontSave);
        await choosing;
        (settings.IsOpen, run.IsOpen).Should().Be((false, true), "the screen under it shows already, so no move closes Settings");
    }

    private sealed class TypedPage : ISettingsForm
    {
        public TypedPage() => DiscardCommand = ScreenCommand.Of(() => HasUnsavedChanges = false);

        public bool HasUnsavedChanges { get; private set; } = true;

        public ScreenCommand SaveCommand { get; } = ScreenCommand.Of(() => { });

        public ScreenCommand DiscardCommand { get; }
    }

    [Test]
    public void Each_screen_is_listed_as_itself_once()
    {
        var screens = AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen).Select(e => e.Address).ToList();

        screens.Should().OnlyHaveUniqueItems("a tab is named after the one entry that is its screen");
        screens.Should().Contain(["schedule", "employees", "attendance/summary", "punch-clocks", "payroll"]);
    }

    [Test]
    public async Task Find_has_each_screen_by_the_Menus_name_and_its_tabs()
    {
        await using var context = AppServices.NewContext();
        var found = AppMenu.FoundScreens(context.Services);

        foreach (var screen in AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).Where(e => e.IsScreen))
        {
            QuickFindState.Match(found, screen.Label).Select(r => r.Address).Should().Contain(screen.Address);
            QuickFindState.Match(found, screen.TabName)[0].Address.Should().Be(screen.Address, "it's what its tab reads");
        }
    }

    [Test]
    public async Task All_Settings_opens_Settings_on_its_first_page()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await ShowAsync(menu, "Settings");

        await ChooseAsync(menu, "All Settings");

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.Attendance);
    }

    [Test]
    public async Task A_user_sees_only_what_their_rights_let_them_and_no_module_with_nothing_in_it()
    {
        await using var context = AppServices.NewContext().SignedInAs(new SignedInUser(
            2, "line", "Line Lead", false, [new(AccessArea.Schedule, true, true), new(AccessArea.Employees, true, false)]));

        var menu = await OpenAsync(context);

        Modules(menu).Should().Equal("General", "Schedule", "Employees", "Settings");
        await ShowAsync(menu, "Employees");
        Entries(menu).Should().Equal(["Employee List", "Departments"], "New takes the right to change employees");

        await ShowAsync(menu, "Settings");
        Entries(menu).Should().Equal("My Account", "All Settings", "About");
    }

    [Test]
    public async Task Up_and_Down_go_round_the_modules()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "payroll");

        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Settings"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("General"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Settings"));
    }

    [Test]
    public async Task On_an_entry_Up_and_Down_stay_among_the_entries()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "payroll");
        await menu.Find(".main-menu-entry").FocusAsync(new FocusEventArgs());

        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        Showing(menu).Should().Be("Payroll", "the module changes only from the modules' side");
    }

    [Test]
    public async Task Pointing_at_a_module_shows_its_entries_once_the_pointer_rests_there()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Attendance").TriggerEventAsync("onmouseenter", new MouseEventArgs());

        await menu.WaitForAssertionAsync(() => Entries(menu).Should().Equal(
            "Attendance Summary", "Unmatched Punches", "Punch Records", "Manual Entries", "Punch Clocks"));
    }

    /// <summary>A clock whose timers never go off: the pointer is on the entries before the module's wait is over, however slow the PC.</summary>
    private sealed class StillClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new Unwound();

        private sealed class Unwound : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Test]
    public async Task A_module_only_crossed_on_the_way_to_an_entry_isnt_shown()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton<TimeProvider>(new StillClock());
        var menu = await OpenAsync(context);
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);

        var crossed = menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Attendance").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await menu.Find(".main-menu-entries").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await crossed;

        Showing(menu).Should().Be("Schedule");
    }

    [Test]
    public async Task Opened_under_a_pointer_that_lies_still_it_stays_on_its_module_until_the_pointer_moves()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Attendance").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        Showing(menu).Should().Be("Schedule");

        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Attendance"));
    }

    [Test]
    public async Task Pointing_at_another_module_from_an_entry_leaves_the_keys_working()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context, "payroll");
        await menu.InvokeAsync(menu.Instance.PointerMovedAsync);
        await menu.Find(".main-menu-entry").FocusAsync(new FocusEventArgs());

        await menu.FindAll(".main-menu-module").Single(m => m.TextContent.Trim() == "Attendance").TriggerEventAsync("onmouseenter", new MouseEventArgs());
        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Attendance"));
        await menu.Find(".main-menu").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        await menu.WaitForAssertionAsync(() => Showing(menu).Should().Be("Payroll", "the cursor is on the module pointed at, not on the entry that went"));
    }

    [Test]
    public async Task Another_screen_closes_it_but_not_another_record_of_the_same()
    {
        await using var context = AppServices.NewContext();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var menu = await OpenAsync(context, "employees");

        await menu.InvokeAsync(() => navigation.NavigateTo("employees/42"));
        menu.FindAll(".main-menu").Should().HaveCount(1, "the address only followed the screen's tabs");

        await menu.InvokeAsync(() => navigation.NavigateTo("holidays"));
        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }

    [Test]
    public async Task A_press_outside_closes_it()
    {
        await using var context = AppServices.NewContext();
        var menu = await OpenAsync(context);

        await menu.InvokeAsync(menu.Instance.CloseFromPageAsync);

        await menu.WaitForAssertionAsync(() => menu.FindAll(".main-menu").Should().BeEmpty());
    }
}
