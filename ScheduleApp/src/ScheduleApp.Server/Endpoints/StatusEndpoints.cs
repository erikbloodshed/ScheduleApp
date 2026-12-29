using ScheduleApp.UseCases.Status;

namespace ScheduleApp.Server.Endpoints;

/// <summary><c>GET /status</c>: which app this is and its version, for anyone, with no session (docs/plan/server.md).</summary>
internal static class StatusEndpoints
{
    /// <summary>The server's version, which the app has to be of too (AppVersionCheck).</summary>
    public static string Version { get; } = BuildVersion.Of(typeof(StatusEndpoints).Assembly);

    public static IEndpointRouteBuilder MapStatus(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/status", () => new ServerStatus(ServerStatus.AppName, Version, ServerStatus.CurrentApiVersion));
        return endpoints;
    }
}
