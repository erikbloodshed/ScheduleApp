using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ScheduleApp.Server.Changes;

/// <summary>
/// Where every signed-in app hears of ScheduleApp's changes (docs/adr/0005): <c>/hubs/changes</c>, a SignalR hub only a running
/// session can join. It sends <c>Changed(area, id)</c>; the apps call nothing on it.
/// </summary>
[Authorize]
internal sealed class ChangesHub : Hub
{
    public const string Path = "/hubs/changes";

    public const string ChangedMethod = "Changed";
}
