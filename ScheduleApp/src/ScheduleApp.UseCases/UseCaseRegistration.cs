using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Saving;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using ScheduleApp.UseCases.Status;

namespace ScheduleApp.UseCases;

/// <summary>
/// The use cases' implementations, which run on ScheduleApp Server alone (docs/adr/0010): registered by the server and by the
/// tests that run them in process, over the repositories Infrastructure registers. The app registers ScheduleApp.Client's
/// classes behind the same interfaces instead.
/// </summary>
public static class UseCaseRegistration
{
    public static IServiceCollection AddScheduleAppUseCases(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SaveOnce>();
        services.AddScoped<ISignIn, SignIn>();
        services.AddScoped<IMyAccount, MyAccount>();
        services.AddScoped<IUserEditor, UserEditor>();
        services.AddSingleton<BackupRounds>();
        services.AddScoped<IServerSettings, ServerSettings>();
        services.AddScoped<IServerAbout, ServerAboutReader>();
        services.AddScoped<IEmployeeQueries, EmployeeQueries>();
        services.AddScoped<IEmployeeEditor, EmployeeEditor>();
        services.AddScoped<IScheduleQueries, ScheduleQueries>();
        services.AddScoped<IScheduleEditor, ScheduleEditor>();
        services.AddScoped<IHolidayEditor, HolidayEditor>();
        services.AddScoped<AttendanceReader>();
        services.AddScoped<IAttendanceQueries, AttendanceQueries>();
        services.AddScoped<IPunchEditor, PunchEditor>();
        services.AddScoped<IPayrollQueries, PayrollQueries>();
        services.AddScoped<IPayrollEditor, PayrollEditor>();
        services.AddScoped<ISettingsEditor, SettingsEditor>();
        services.AddSingleton<ConnectedClocks>();
        services.AddScoped<IPunchClocks, PunchClockDesk>();
        services.AddScoped<PunchUploads>();
        return services;
    }
}
