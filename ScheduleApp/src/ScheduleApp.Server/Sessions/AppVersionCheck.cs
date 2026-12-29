using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Server.Endpoints;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Sessions;

/// <summary>An endpoint only the ScheduleApp app calls, answered to one of the server's version alone (docs/adr/0002).</summary>
/// <param name="AlsoUntold">
/// Whether an app that says no version, made before apps said theirs, is answered too: its sign-in panel shows a refusal only
/// once it asks who signs in, so it's let ask that, and refused as someone does. It's let sign out, as below.
/// </param>
/// <param name="AlsoAnother">
/// Whether an app that says another version is answered too: the sign-in, so a window locked over someone's work as the server
/// was updated still opens to their password, for what they typed to be read; and the sign-out, as it's closed to be updated.
/// </param>
internal sealed record ForTheApp(bool AlsoUntold = false, bool AlsoAnother = false);

/// <summary>
/// Refuses the app's requests when it isn't of the server's version (docs/adr/0002, AppVersionRules), before the request is
/// read, a session looked up or anything saved: as a rule's refusal, whose words an app of any version shows.
/// </summary>
internal static class AppVersionCheck
{
    public static IApplicationBuilder UseAppVersionCheck(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<ForTheApp>() is { } endpoint)
        {
            var version = context.Request.Headers[WireHeaders.AppVersion].ToString() is { Length: > 0 } said ? said : null;
            if (!(version is null ? endpoint.AlsoUntold : endpoint.AlsoAnother))
            {
                AppVersionRules.EnsureSame(version, StatusEndpoints.Version);
            }
        }

        return next(context);
    });
}
