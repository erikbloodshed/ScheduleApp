using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Services;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Backups;

/// <summary>
/// The server's backups by the clock (docs/adr/0020): a round (BackupRounds) once it's listening, and every hour after, so
/// a server left on for months takes one a day. None of it holds up the start, which Windows waits only so long for. A
/// round that fails is logged, and the next tries again.
/// </summary>
internal sealed class DailyBackups(
    BackupRounds rounds, BackupSchedule schedule, IHostApplicationLifetime lifetime, ILogger<DailyBackups> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!schedule.IsDaily)
        {
            return;
        }

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        {
            await started.Task.WaitAsync(stoppingToken);
        }

        using var hourly = new PeriodicTimer(AutomaticBackups.CheckEvery);
        try
        {
            do
            {
                await RoundAsync(stoppingToken);
            }
            while (await hourly.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is stopping.
        }
    }

    private async Task RoundAsync(CancellationToken cancellationToken)
    {
        try
        {
            await rounds.RunAsync(cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            ServerLog.BackupRoundFailed(logger, failure);
        }
    }
}

/// <summary>The automatic backups' messages in the server's log.</summary>
internal sealed class BackupsLog(ILogger<DailyBackups> logger) : IBackupsLog
{
    public void Information(string message) => ServerLog.Backups(logger, message);

    public void Warning(string message, Exception? exception = null) => ServerLog.BackupsProblem(logger, exception, message);
}
