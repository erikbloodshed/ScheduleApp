using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Infrastructure;

/// <summary>
/// The DbContext <c>dotnet ef</c> makes migrations and the compiled model with, on the developer's database. No password
/// is in it: Npgsql reads the developer's pgpass.conf.
/// </summary>
public sealed class ScheduleAppDbContextFactory : IDesignTimeDbContextFactory<ScheduleAppDbContext>
{
    public const string DevelopmentConnectionString = "Host=localhost;Database=scheduleapp;Username=scheduleapp";

    public ScheduleAppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ScheduleAppDbContext>();
        ScheduleAppDbContext.Configure(options, Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? DevelopmentConnectionString);
        return new ScheduleAppDbContext(options.AddInterceptors(new EarlierTablesGuard()).Options);
    }
}
