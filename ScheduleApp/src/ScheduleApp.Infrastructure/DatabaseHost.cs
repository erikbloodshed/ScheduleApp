using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Infrastructure.PunchClocks;
using ScheduleApp.Infrastructure.Repositories;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure;

/// <summary>
/// The database, every repository and the punch clock's reader, registered the one way ScheduleApp Server and the tests register them (docs/adr/0008): a
/// singleton factory of short-lived contexts that's also the unit of work, so a use case's writes share one transaction.
/// </summary>
public static class DatabaseHost
{
    public const string ConnectionStringName = "Default";

    public static IServiceCollection AddScheduleAppDatabase(this IServiceCollection services, IConfiguration configuration, TimeProvider? clock = null)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");
        var factory = new SharedTransactionDbContextFactory(connectionString, clock);
        services.AddSingleton(factory);
        services.AddSingleton<IDbContextFactory<ScheduleAppDbContext>>(factory);
        services.AddSingleton<IUnitOfWork>(factory);
        services.AddSingleton<IDatabaseInfo>(new DatabaseInfo(connectionString, ScheduleAppDbContext.Section));

        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<ISessionRepository, SessionRepository>();
        services.AddSingleton<ISecuritySettingsRepository, SecuritySettingsRepository>();
        services.AddSingleton<ISaveKeyRepository, SaveKeyRepository>();
        services.AddSingleton<IDepartmentRepository, DepartmentRepository>();
        services.AddSingleton<IEmployeeRepository, EmployeeRepository>();
        services.AddSingleton<IHolidayRepository, HolidayRepository>();
        services.AddSingleton<IScheduleRepository, ScheduleRepository>();
        services.AddSingleton<IPunchRepository, PunchRepository>();
        services.AddSingleton<IPayrollRepository, PayrollRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IPunchClockReader, PunchClockReader>();
        return services;
    }
}
