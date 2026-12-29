using Microsoft.Extensions.Hosting;
using Serilog;
using ScheduleApp.Client.Connection;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Maui.Services;

/// <summary>
/// Signs out of ScheduleApp Server as the app ends (the window closed, Windows ending it, another server opened), so Settings →
/// Server doesn't list a sign-in nobody holds any more: the token lives only in this process. It waits at most
/// <see cref="WaitsFor"/>, so a server out of reach doesn't hold the window's closing up; a sign-in left behind that way
/// ends when the same user next signs in on this PC (ISignIn), or when its hours are up.
/// </summary>
public sealed class SignOutAsAppEnds(IMyAccount account, SessionToken session) : IHostedService
{
    private static readonly TimeSpan WaitsFor = TimeSpan.FromSeconds(3);

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (session.Token is null)
        {
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(WaitsFor);
        try
        {
            await account.SignOutAsync(timeout.Token);
            Log.Information("Signed out of ScheduleApp Server as the app ended");
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Couldn't sign out of ScheduleApp Server as the app ended: the sign-in ends when its hours are up");
        }
    }
}
