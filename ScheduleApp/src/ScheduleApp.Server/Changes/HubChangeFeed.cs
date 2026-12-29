using Microsoft.AspNetCore.SignalR;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Server.Changes;

/// <summary>
/// The server's change feed (docs/adr/0005): each change a use case published, sent to every app joined to
/// <see cref="ChangesHub"/>. Sent without waiting, after the save it follows, so a failure to send is logged and the save
/// stands; an app that missed it reloads when its line comes back.
/// </summary>
internal sealed class HubChangeFeed(IHubContext<ChangesHub> hub, ILogger<HubChangeFeed> logger) : IChangeFeed
{
    public void Published(ChangeArea area, long id) => _ = SendAsync(area, id);

    private async Task SendAsync(ChangeArea area, long id)
    {
        try
        {
            await hub.Clients.All.SendAsync(ChangesHub.ChangedMethod, area, id);
        }
        catch (Exception exception)
        {
            ServerLog.ChangeNotSent(logger, exception, area.ToString(), id);
        }
    }
}
