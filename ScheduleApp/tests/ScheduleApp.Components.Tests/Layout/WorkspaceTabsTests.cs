using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.Components.Layout;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.Presentation.Employees;

namespace ScheduleApp.Components.Tests.Layout;

/// <summary>WorkspaceState and its strip: which tabs there are, what shows as one is picked or closed, and what's asked first.</summary>
public class WorkspaceTabsTests
{
    private static string[] Titles(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab-link").Select(t => t.TextContent.Trim())];

    private static string? Showing(IRenderedComponent<WorkspaceTabs> strip) => strip.FindAll(".record-tab.active .record-tab-link").SingleOrDefault()?.TextContent.Trim();

    private static NavigationManager Navigation(BunitContext context) => context.Services.GetRequiredService<NavigationManager>();

    private static Task ClickAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.InvokeAsync(() => strip.FindAll(".record-tab-link").Single(t => t.TextContent.Trim() == title).ClickAsync(new MouseEventArgs()));

    private static string?[] Tooltips(IRenderedComponent<WorkspaceTabs> strip) => [.. strip.FindAll(".record-tab").Select(t => t.GetAttribute("data-title"))];

    private static Task CloseAsync(IRenderedComponent<WorkspaceTabs> strip, string title) =>
        strip.InvokeAsync(() => strip.FindAll(".record-tab").Single(t => t.TextContent.Trim() == title).QuerySelector(".record-tab-close")!.ClickAsync(new MouseEventArgs()));

    /// <summary>The strip on <paramref name="address"/>, in the window's first tab.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> StartAsync(BunitContext context, string address)
    {
        Navigation(context).NavigateTo(address);
        var strip = context.Render<WorkspaceTabs>();
        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().ContainSingle());
        return strip;
    }

    /// <summary>The strip with a tab for each of <paramref name="addresses"/>, each added by the + but the first, the last one showing.</summary>
    private static async Task<IRenderedComponent<WorkspaceTabs>> OpenAsync(BunitContext context, params string[] addresses)
    {
        var strip = await StartAsync(context, addresses[0]);
        foreach (var address in addresses.Skip(1))
        {
            await PlusAsync(strip);
            await PickAsync(context, strip, address);
        }

        await strip.WaitForAssertionAsync(() => strip.FindAll(".record-tab").Should().HaveCount(addresses.Length));
        return strip;
    }

    private static WorkspaceState Workspace(BunitContext context) => context.Services.GetRequiredService<WorkspaceState>();

    private static Task<bool> PickAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, string address) =>
        strip.InvokeAsync(() => Workspace(context).OpenAsync(address));

    private static Task PlusAsync(IRenderedComponent<WorkspaceTabs> strip) => strip.InvokeAsync(() => strip.Find(".workspace-new-tab").ClickAsync(new MouseEventArgs()));

    private static Task ChooseAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, string entry) =>
        strip.InvokeAsync(() => context.Services.GetRequiredService<MainMenuState>()
            .ChooseAsync(AppMenu.Modules.SelectMany(m => m.Groups).SelectMany(g => g).First(e => e.Label == entry)));

    private static string At(BunitContext context) => Navigation(context).ToBaseRelativePath(Navigation(context).Uri);

    /// <summary>Does what asks about unsaved changes, and answers <paramref name="answer"/>.</summary>
    private static async Task AnsweringAsync(BunitContext context, IRenderedComponent<WorkspaceTabs> strip, UnsavedChangesAnswer answer, Func<Task> asks)
    {
        var questions = context.Services.GetRequiredService<Confirmations>();
        var asking = asks();
        for (var tries = 0; questions.Question is null && tries < 300; tries++)
        {
            await Task.Delay(10);
        }

        await strip.InvokeAsync(() => questions.Answer(answer));
        await asking;
    }

    [Test]
    public async Task Whats_picked_takes_the_tab_showing_wherever_its_picked()
    {
        await using var context = AppServices.NewContext();
        var strip = await StartAsync(context, "home");

        await ChooseAsync(context, strip, "Employee List");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Employees"));

        await PickAsync(context, strip, "payroll");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Payroll"));

        await ChooseAsync(context, strip, "Home");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Home"));
        strip.FindAll(".record-tab-close").Should().BeEmpty("there'd be nothing to show");
    }

    [Test]
    public async Task A_screen_another_tab_has_is_gone_to_and_the_Home_its_picked_on_closes()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "schedule", "payroll");

        await PlusAsync(strip);
        Titles(strip).Should().Equal("Schedule", "Payroll", "Home");
        await PickAsync(context, strip, "schedule");

        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Schedule", "Payroll"));
        Showing(strip).Should().Be("Schedule");
    }

    [Test]
    public async Task Changes_are_asked_about_before_another_screen_takes_the_tab_and_not_before_another_tab_shows()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "payroll", "employees");
        var employees = context.Services.GetRequiredService<EmployeesState>();
        await strip.InvokeAsync(() => employees.Form = employees.Form with { LastName = "Cruz" });
        await strip.WaitForAssertionAsync(() => Tooltips(strip)[1].Should().EndWith("(unsaved changes)"));

        await ClickAsync(strip, "Payroll");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Payroll"));
        await ClickAsync(strip, "Employees");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Employees"));
        employees.Form.LastName.Should().Be("Cruz");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.Cancel, () => ChooseAsync(context, strip, "Holidays"));
        (employees.Form.LastName, At(context)).Should().Be(("Cruz", "employees"), "Cancel stays");

        await AnsweringAsync(context, strip, UnsavedChangesAnswer.DontSave, () => ChooseAsync(context, strip, "Holidays"));
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Payroll", "Holidays"));
        employees.HasUnsavedChanges.Should().BeFalse();
    }

    [Test]
    public async Task The_tab_showing_closed_gives_way_to_the_one_after_it_or_else_before()
    {
        await using var context = AppServices.NewContext();
        var strip = await OpenAsync(context, "schedule", "payroll", "holidays");

        await CloseAsync(strip, "Holidays");
        await strip.WaitForAssertionAsync(() => (Showing(strip), Titles(strip).Length).Should().Be(("Payroll", 2)));

        await ClickAsync(strip, "Schedule");
        await strip.WaitForAssertionAsync(() => Showing(strip).Should().Be("Schedule"));
        await CloseAsync(strip, "Schedule");
        await strip.WaitForAssertionAsync(() => Titles(strip).Should().Equal("Payroll"));
        Showing(strip).Should().Be("Payroll");
    }
}
