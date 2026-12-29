using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting.WindowsServices;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Infrastructure;
using ScheduleApp.Infrastructure.Services;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Backups;

/// <summary>Registers the server's backups: the ones asked for and before an update, and the day's (docs/adr/0020).</summary>
internal static class BackupsRegistration
{
    /// <summary>What the day's backups keep, beside the server's settings: the second folder, what was taken, and what went wrong.</summary>
    public const string RecordFile = "backups.json";

    public static IServiceCollection AddBackups(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IViewStateStore>(new JsonViewStateStore(Path.Combine(ServerHost.DataFolder(configuration), RecordFile)));
        services.AddSingleton(provider => new DatabaseBackups(
            provider.GetRequiredService<IDbContextFactory<ScheduleAppDbContext>>(),
            ServerHost.BackupsFolder(configuration),
            configuration["Backups:ToolsFolder"],
            provider.GetRequiredService<IViewStateStore>()));
        services.AddSingleton<IServerBackups>(provider => provider.GetRequiredService<DatabaseBackups>());

        // The installed service's alone, unless Backups:Daily says otherwise: one run by hand, or a test's, takes none by itself.
        services.AddSingleton(new BackupSchedule(configuration.GetValue<bool?>("Backups:Daily") ?? WindowsServiceHelpers.IsWindowsService()));
        services.AddSingleton<IBackupsLog, BackupsLog>();
        services.AddSingleton(provider => new AutomaticBackups(
            provider.GetRequiredService<DatabaseBackups>(), provider.GetRequiredService<IViewStateStore>(), provider.GetRequiredService<IBackupsLog>(),
            new AutomaticBackupWords("Settings → Backups")));
        services.AddHostedService<DailyBackups>();
        return services;
    }
}
