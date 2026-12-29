using Microsoft.AspNetCore.Components;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Presentation.Screens;
using ScheduleApp.Components.Pages.Settings;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Payroll;

namespace ScheduleApp.Components.Layout;

/// <summary>
/// An entry of the Menu: a screen at its <see cref="Address"/>, or a page of Settings; with neither, Settings itself. One that does
/// something in a screen (New) has the screen's address too, and what it does there (<see cref="Start"/>).
/// </summary>
/// <param name="Label">Its name, a word or a few.</param>
/// <param name="Icon">Its icon, before the name.</param>
public sealed record MenuEntry(string Label, AppIcon Icon)
{
    public string? Address { get; private init; }

    public SettingsPage? Page { get; private init; }

    /// <summary>What it does in its screen, on the screen's state; null when it only shows the screen.</summary>
    public Func<IServiceProvider, Task>? Start { get; private init; }

    /// <summary>Whether it's the screen itself, which names its tab, not a way into one the Menu lists elsewhere.</summary>
    public bool IsScreen { get; private init; }

    /// <summary>The name on its tab, whatever the tab shows of it: its label, or the screen's own heading where the label says List.</summary>
    public string TabName { get => field ?? Label; init; }

    /// <summary>Whether Home has a shortcut to it.</summary>
    public bool OnHome { get; init; }

    /// <summary>The right it takes, for a screen: to see it, or for New to change what's in it.</summary>
    private AccessArea? Area { get; init; }

    /// <summary>Whether it starts a new record in its screen, which takes the right to change what's in it.</summary>
    public bool IsNew { get; private init; }

    /// <summary>The first screen, for everyone.</summary>
    public static MenuEntry Home { get; } = new("Home", AppIcon.Home) { Address = "home", IsScreen = true };

    /// <summary>A screen, for whoever may see <paramref name="area"/>.</summary>
    public static MenuEntry Screen(string label, AppIcon icon, string address, AccessArea area, Func<IServiceProvider, Task>? start = null) =>
        new(label, icon) { Address = address, Area = area, Start = start, IsScreen = true };

    /// <summary>A new record in the screen at <paramref name="address"/>, for whoever may change what's in it.</summary>
    public static MenuEntry New(string label, string address, AccessArea area, Func<IServiceProvider, Task> start) =>
        new(label, AppIcon.Add) { Address = address, Area = area, IsNew = true, Start = start };

    /// <summary>A page of Settings, by its own name, for whoever Settings lists it for.</summary>
    public static MenuEntry Setting(SettingsPage page, AppIcon icon) => new(page.Name, icon) { Page = page };

    /// <summary>Whether whoever is signed in has it in their Menu.</summary>
    public bool IsListed(IServiceProvider services) =>
        Area is { } area ? services.GetRequiredService<CurrentUserState>() is var user && (IsNew ? user.CanEdit(area) : user.CanView(area)) : Page?.IsListed(services) ?? true;

    /// <summary>Whether it's the screen at <paramref name="path"/>, or whose record is.</summary>
    public bool IsAt(string path) =>
        IsScreen && Address is { } address
        && (string.Equals(path, address, StringComparison.OrdinalIgnoreCase) || path.StartsWith(address + "/", StringComparison.OrdinalIgnoreCase));
}

/// <summary>A module of the Menu: what the shop calls a part of the work, with its entries in groups, a line between two.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Icon">Its icon.</param>
/// <param name="Tint">The class with its colour (app.css), which it and its entries share.</param>
/// <param name="Groups">Its entries.</param>
public sealed record MenuModule(string Label, AppIcon Icon, string Tint, IReadOnlyList<IReadOnlyList<MenuEntry>> Groups);

/// <summary>
/// What the app can do, by module, the one list the Menu, Home's shortcuts and Find's
/// screens are read from, and the window's tabs named from. A new screen is a line here, in the module its work belongs to.
/// </summary>
public static class AppMenu
{
    public static IReadOnlyList<MenuModule> Modules { get; } =
    [
        new("General", AppIcon.Home, "tint-general",
        [
            [MenuEntry.Home],
            [MenuEntry.Setting(SettingsPages.Backups, AppIcon.Save)],
        ]),
        new("Schedule", AppIcon.Plan, "tint-schedule",
        [
            [
                MenuEntry.Screen("Schedule", AppIcon.Plan, "schedule", AccessArea.Schedule) with { OnHome = true },
                MenuEntry.Screen("Holidays", AppIcon.DailyChecks, "holidays", AccessArea.Schedule),
            ],
        ]),
        new("Employees", AppIcon.Customers, "tint-employees",
        [
            [
                MenuEntry.New("New Employee", "employees", AccessArea.Employees, NewEmployeeAsync),
                MenuEntry.Screen("Employee List", AppIcon.Customers, "employees", AccessArea.Employees) with { OnHome = true, TabName = "Employees" },
                MenuEntry.Setting(SettingsPages.Departments, AppIcon.Folder),
            ],
        ]),
        new("Attendance", AppIcon.Reports, "tint-attendance",
        [
            [
                MenuEntry.Screen("Attendance Summary", AppIcon.Reports, "attendance/summary", AccessArea.Attendance) with { OnHome = true },
                MenuEntry.Screen("Unmatched Punches", AppIcon.Warning, "attendance/unmatched", AccessArea.Attendance),
            ],
            [
                MenuEntry.Screen("Punch Records", AppIcon.BatchSheets, "attendance/punches", AccessArea.Attendance) with { OnHome = true },
                MenuEntry.Screen("Manual Entries", AppIcon.Edit, "attendance/manual-entries", AccessArea.Attendance) with { OnHome = true },
            ],
            [MenuEntry.Screen("Punch Clocks", AppIcon.Sync, "punch-clocks", AccessArea.PunchClocks) with { OnHome = true }],
        ]),
        new("Payroll", AppIcon.Calculate, "tint-payroll",
        [
            [
                MenuEntry.New("New Payroll", "payroll", AccessArea.Payroll, s => s.GetRequiredService<PayrollState>().NewCommand.ExecuteAsync()) with { OnHome = true },
                MenuEntry.Screen("Payroll", AppIcon.Calculate, "payroll", AccessArea.Payroll) with { OnHome = true },
            ],
        ]),
        new("Settings", AppIcon.Settings, "tint-settings",
        [
            [
                MenuEntry.Setting(SettingsPages.Attendance, AppIcon.Reports),
                MenuEntry.Setting(SettingsPages.Payroll, AppIcon.Calculate),
                MenuEntry.Setting(SettingsPages.PunchClock, AppIcon.Sync),
                MenuEntry.Setting(SettingsPages.MyAccount, AppIcon.Account),
            ],
            [new MenuEntry("All Settings", AppIcon.Settings)],
            [MenuEntry.Setting(SettingsPages.About, AppIcon.About)],
        ]),
    ];

    // What's typed on its one form is asked about first, by its page or, while that isn't up yet, here.
    private static async Task NewEmployeeAsync(IServiceProvider services)
    {
        var employees = services.GetRequiredService<EmployeesState>();
        using var answers = services.GetRequiredService<Confirmations>().AnswerFor(employees);
        await employees.NewCommand.ExecuteAsync();
    }

    /// <summary>The screen at <paramref name="path"/>, or whose record is; null for none of the Menu's.</summary>
    public static MenuEntry? ScreenAt(string path) =>
        Modules.SelectMany(module => module.Groups).SelectMany(group => group).FirstOrDefault(entry => entry.IsAt(path));

    /// <summary>The screens whoever is signed in may see, as Find lists them.</summary>
    public static IReadOnlyList<FoundRecord> FoundScreens(IServiceProvider services) =>
    [
        .. Modules.SelectMany(module => module.Groups.SelectMany(entries => entries)
            .Where(entry => entry.IsScreen && entry.IsListed(services))
            .Select(entry => new FoundRecord(entry.Address!, entry.Label, "Screen", module.Label) { OtherName = entry.TabName })),
    ];

    /// <summary>The module <paramref name="entry"/> is in.</summary>
    public static MenuModule ModuleOf(MenuEntry entry) => Modules.First(module => module.Groups.Any(group => group.Contains(entry)));

    /// <summary>The address showing, from the app's root and with nothing after it: "employees/42".</summary>
    public static string ScreenPath(this NavigationManager navigation) => navigation.ScreenPath(navigation.Uri);

    /// <summary><paramref name="address"/>, wherever it's from, as <see cref="ScreenPath(NavigationManager)"/> has the one showing; empty for one outside the app.</summary>
    public static string ScreenPath(this NavigationManager navigation, string address)
    {
        var uri = navigation.ToAbsoluteUri(address).ToString();
        return uri.StartsWith(navigation.BaseUri, StringComparison.OrdinalIgnoreCase) ? navigation.ToBaseRelativePath(uri).Split('?', '#')[0].Trim('/') : string.Empty;
    }
}
