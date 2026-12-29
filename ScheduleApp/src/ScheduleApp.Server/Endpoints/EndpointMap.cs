using ScheduleApp.Server.Changes;
using ScheduleApp.Server.Sessions;

namespace ScheduleApp.Server.Endpoints;

/// <summary>Every endpoint of the server's, by who may ask it (docs/adr/0002). A new area's go with the app's own.</summary>
internal static class EndpointMap
{
    public static void MapEndpoints(this IEndpointRouteBuilder server)
    {
        // The app's own, answered only to one of the server's version.
        var own = server.MapGroup(string.Empty).WithMetadata(new ForTheApp());
        own.MapAccounts();
        own.MapServerSettings();
        own.MapStaff();
        own.MapAttendance();
        own.MapPayroll();
        own.MapSettings();

        // Whoever asks: a check that the server is up, and an app's line for changes, which has it load again.
        server.MapStatus();
        server.MapHub<ChangesHub>(ChangesHub.Path);
    }
}
