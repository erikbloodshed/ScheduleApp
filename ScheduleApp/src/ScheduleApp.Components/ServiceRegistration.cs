using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Components.App;
using ScheduleApp.Client;
using ScheduleApp.Client.Connection;
using ScheduleApp.Components.Layout;
using ScheduleApp.Components.Shared;
using ScheduleApp.Components.Vim;
using ScheduleApp.Components.Files;
using ScheduleApp.Components.Pages.Payroll;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Attendance;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Payroll;
using ScheduleApp.Presentation.PunchClocks;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.Presentation.Settings;

namespace ScheduleApp.Components;

/// <summary>
/// The app's composition root (docs/adr/0010): what the screens need, registered once for the window. The screen states
/// are scoped, one set per page the web view loads, so a reload builds them afresh; what outlives a page (the lock, the
/// view state) is a singleton. The use cases are ScheduleApp.Client's, over HTTPS to ScheduleApp Server (docs/adr/0002): nothing
/// here reaches the database.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddScheduleApp(this IServiceCollection services, IConfiguration configuration, string viewStateFile)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // One store for the process, so its lock covers every page the web view loads.
        services.AddSingleton<IViewStateStore>(new JsonViewStateStore(viewStateFile));
        services.AddSingleton(Log.Logger);

        // The use cases over HTTPS to ScheduleApp Server (docs/adr/0002), at the address the install set, its certificate pinned
        // (docs/adr/0003): one connection and one sign-in for the process.
        services.AddScheduleAppClient(ServerOptionsOf(configuration));
        services.AddSingleton<IServerLink, ServerLink>();
        services.AddSingleton<CurrentUserState>();
        services.AddScoped<SignInState>();
        services.AddScoped<MyAccountState>();
        services.AddScoped<UsersState>();
        services.AddScoped<ServerSessionsState>();
        services.AddScoped<ServerBackupsState>();
        services.AddScoped<AttendanceSettingsState>();
        services.AddScoped<PayrollSettingsState>();
        services.AddScoped<PunchClockSettingsState>();
        services.AddScoped<DepartmentsState>();
        services.AddScoped<EmployeesState>();
        services.AddScoped<ScheduleServices>();
        services.AddScoped<ScheduleState>();
        services.AddScoped<HolidaysState>();
        services.AddScoped<AttendanceScope>();
        services.AddScoped<ManualEntryState>();
        services.AddScoped<PunchDayState>();
        services.AddScoped<AttendanceState>();
        services.AddScoped<PunchesState>();
        services.AddScoped<ManualEntriesState>();
        services.AddScoped<PayrollServices>();
        services.AddScoped<PayrollRunState>();
        services.AddScoped<PayrollNewcomersState>();
        services.AddScoped<PayrollState>();
        services.AddScoped<PunchClocksState>();
        services.AddScoped<BackupWatchState>();
        services.AddScoped<QuickFindState>();
        services.AddScoped<HomeState>();

        // The screens whose forms the window has tabs for, and asks about as it closes.
        services.AddScoped<IOpenForms>(provider => provider.GetRequiredService<EmployeesState>());
        services.AddScoped<IWorkspaceView, EmployeesWorkspaceView>();
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<MainWindowState>();
        services.AddScoped<MainMenuState>();
        services.AddScoped<WorkspaceState>();

        // Whether the window is locked, one for the process, so the page loading again keeps it.
        services.AddSingleton(new AppLock(TimeProvider.System));

        // The Vim keys, for this page: ticking the box in Settings → Keyboard turns them on or off at once.
        services.AddScoped(provider => new KeyboardState(
            provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<VimKeysState>().Set));

        services.AddScreenReloads<ChangeReloads>();
        services.AddScreenReloads<DayReloads>();
        services.AddSharedComponents<VimKeysState>("ScheduleApp", "An employee has changes you haven't saved.");
        services.AddSettingsDialog(Pages.Settings.SettingsPages.All);
        services.AddAbout(viewStateFile);
        services.AddSingleton<IAboutPart, ServerAboutPart>();

        // The web view's own print dialog.
        services.AddScoped<IPagePrinter, WebViewPagePrinter>();
        services.AddScoped<PayslipPreview>();
        services.AddScoped<WorkbookDialogs>();

        return services;
    }

    /// <summary>The server the app talks to: Server:Address and Server:Fingerprint, from installation.ini or appsettings.json.</summary>
    public static ServerOptions ServerOptionsOf(IConfiguration configuration) =>
        new(new Uri(configuration["Server:Address"] ?? ServerOptions.DefaultAddress), configuration["Server:Fingerprint"]);
}
