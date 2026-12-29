using Npgsql;
using Tinapayan.Shared.Core.Interfaces;

namespace ScheduleApp.Server;

/// <summary>
/// The database made ready as ScheduleApp Server starts, before its other services and before it listens: PostgreSQL waited for,
/// then the database brought up to this build (docs/plan/server.md). It runs once Windows has been told the service
/// started. Windows waits only about 30 seconds to be told, and never starts again a service that didn't say so: after a
/// power cut PostgreSQL refuses everyone while it recovers, and a server that gave up on it stayed stopped.
/// </summary>
internal sealed class DatabaseBeforeServing(
    IDatabaseUpdater updater, IHostApplicationLifetime lifetime, ILogger<DatabaseBeforeServing> logger) : IHostedLifecycleService
{
    private static readonly TimeSpan TryEvery = TimeSpan.FromSeconds(1);

    /// <summary>After how many refusals it's logged again that it still waits: every 10 minutes or more.</summary>
    private const int LogEvery = 600;

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var begun = false;
        for (var refusals = 0; ; refusals++)
        {
            try
            {
                var update = await updater.UpdateAsync(applying: _ => begun = true, cancellationToken);
                if (update.Applied > 0)
                {
                    var backup = update.Backup?.Path ?? "none";
                    ServerLog.DatabaseUpdated(logger, update.Applied, backup);
                }

                return;
            }
            catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
            {
                // An update that had begun isn't begun again, whatever ended it: it takes another backup first each time.
                if (begun || RefusalIn(failure) is not { } refusal)
                {
                    // Stopped, and so left stopped: Windows starts a server that ends any other way again every minute, to
                    // fail the same way. The host logs the failure.
                    Environment.ExitCode = 1;
                    lifetime.StopApplication();
                    throw;
                }

                if (refusals % LogEvery == 0)
                {
                    ServerLog.WaitingForPostgres(logger, refusal.Message);
                }
            }

            await Task.Delay(TryEvery, cancellationToken);
        }
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// PostgreSQL's own refusal in a failure, within whatever EF Core wrapped it in: it isn't running, it's still starting,
    /// or it went away again. Null for a failure waiting won't change, such as a wrong password.
    /// </summary>
    private static NpgsqlException? RefusalIn(Exception? failure) => failure switch
    {
        null => null,
        NpgsqlException { IsTransient: true } refusal => refusal,
        _ => RefusalIn(failure.InnerException),
    };
}
