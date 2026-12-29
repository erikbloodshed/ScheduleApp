using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Settings;
using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.Components.Tests.Fixtures;
using ScheduleApp.Components.Vim;

namespace ScheduleApp.Components.Tests;

/// <summary>ServiceRegistration.AddScheduleApp: everything the window's pages ask for is registered, and scoped where it must be.</summary>
public class ServiceRegistrationTests
{
    [Test]
    public async Task The_shell_view_model_has_the_shops_heading()
    {
        await using var context = AppServices.NewContext();

        var state = context.Services.GetRequiredService<MainWindowState>();

        // An independent literal, not just internal consistency with Title: this would still pass if Heading derived
        // correctly from a Title that was itself wrong.
        state.Title.Should().Be("Tinapayan Festival Bakeshoppe — Schedule, Attendance and Payroll");
        state.Heading.Should().Be(state.Title.ToUpperInvariant());
    }

    [Test]
    [Arguments(typeof(MainWindowState))]
    [Arguments(typeof(KeyboardState))]
    [Arguments(typeof(Notices))]
    [Arguments(typeof(Confirmations))]
    [Arguments(typeof(Prompts))]
    [Arguments(typeof(UnsavedChangesGuard))]
    [Arguments(typeof(IPagePrinter))]
    [Arguments(typeof(VimKeysState))]
    public async Task Every_screens_services_resolve(Type service)
    {
        await using var context = AppServices.NewContext();

        // Building each one checks that everything its constructor asks for is registered.
        context.Services.GetRequiredService(service).Should().NotBeNull();
    }

    [Test]
    public async Task Every_screens_state_resolves()
    {
        await using var context = AppServices.NewContext();
        var states = typeof(MainWindowState).Assembly.GetExportedTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(ScreenState)))
            .ToList();

        states.Should().NotBeEmpty();
        states.Where(state => context.Services.GetService(state) is null).Should().BeEmpty("a page asks for its state by its type");
    }

    [Test]
    public async Task What_can_hold_unsaved_changes_is_asked_about_as_the_window_closes()
    {
        await using var context = AppServices.NewContext();

        context.Services.GetServices<IOpenForms>().Select(form => form.GetType()).Should()
            .BeEquivalentTo([typeof(EmployeesState), typeof(Tinapayan.Shared.Components.Settings.SettingsSections)]);
    }

    [Test]
    public async Task Each_page_the_window_loads_gets_its_own_screens()
    {
        await using var context = AppServices.NewContext();

        // A scope is a page the web view loads: a reload (after a restore) must build every screen afresh.
        using var firstPage = context.Services.CreateScope();
        using var reloaded = context.Services.CreateScope();

        var first = firstPage.ServiceProvider.GetRequiredService<MainWindowState>();
        first.Should().BeSameAs(firstPage.ServiceProvider.GetRequiredService<MainWindowState>());
        first.Should().NotBeSameAs(reloaded.ServiceProvider.GetRequiredService<MainWindowState>());
    }

    [Test]
    public async Task Ticking_the_keyboard_box_turns_the_vim_keys_on_for_the_page()
    {
        await using var context = AppServices.NewContext();
        var keys = context.Services.GetRequiredService<VimKeysState>();
        var changes = 0;
        keys.Changed += () => changes++;
        keys.IsOn.Should().BeFalse("they're off until the Windows user turns them on");

        context.Services.GetRequiredService<KeyboardState>().IsVimKeysOn = true;

        keys.IsOn.Should().BeTrue();
        changes.Should().Be(1);
    }
}
