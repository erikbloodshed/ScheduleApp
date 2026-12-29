using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Client.Accounts;
using ScheduleApp.Client.Attendance;
using ScheduleApp.Client.Changes;
using ScheduleApp.Client.Connection;
using ScheduleApp.Client.Employees;
using ScheduleApp.Client.Payroll;
using ScheduleApp.Client.Settings;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using ScheduleApp.UseCases.Status;

namespace ScheduleApp.Client;

/// <summary>
/// The use cases as the app reaches them (docs/adr/0002): each interface the screens hold, over HTTPS to ScheduleApp Server. One
/// connection and one session for the process, so the page loading again keeps the sign-in.
/// </summary>
public static class ClientRegistration
{
    public static IServiceCollection AddScheduleAppClient(this IServiceCollection services, ServerOptions options)
    {
        services.AddSingleton(options);
        services.AddSingleton<SessionToken>();
        services.AddSingleton<IServerTrust, ViewStateServerTrust>();
        services.AddSingleton(provider => new ServerConnection(
            options, provider.GetRequiredService<IServerTrust>(), provider.GetRequiredService<SessionToken>()));
        AddUseCaseClients(services);
        services.AddSingleton(provider => new ChangeFeedClient(provider.GetRequiredService<ServerConnection>(), provider.GetRequiredService<SessionToken>()));
        services.AddSingleton<IChangeNotices>(provider => provider.GetRequiredService<ChangeFeedClient>());
        return services;
    }

    /// <summary>The use cases' clients alone, over a connection registered already: the tests' in-memory server's.</summary>
    public static IServiceCollection AddUseCaseClients(this IServiceCollection services)
    {
        services.AddSingleton<ISignIn, SignInClient>();
        services.AddSingleton<IMyAccount, MyAccountClient>();
        services.AddSingleton<IUserEditor, UserEditorClient>();
        services.AddSingleton<IServerSettings, ServerSettingsClient>();
        services.AddSingleton<IServerAbout, ServerAboutClient>();
        services.AddSingleton<IEmployeeQueries, EmployeeQueriesClient>();
        services.AddSingleton<IEmployeeEditor, EmployeeEditorClient>();
        services.AddSingleton<IScheduleQueries, ScheduleQueriesClient>();
        services.AddSingleton<IScheduleEditor, ScheduleEditorClient>();
        services.AddSingleton<IHolidayEditor, HolidayEditorClient>();
        services.AddSingleton<IAttendanceQueries, AttendanceQueriesClient>();
        services.AddSingleton<IPunchEditor, PunchEditorClient>();
        services.AddSingleton<IPunchClocks, PunchClocksClient>();
        services.AddSingleton<IPayrollQueries, PayrollQueriesClient>();
        services.AddSingleton<IPayrollEditor, PayrollEditorClient>();
        services.AddSingleton<ISettingsEditor, SettingsEditorClient>();
        return services;
    }
}
