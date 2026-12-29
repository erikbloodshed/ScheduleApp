using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// Which app ScheduleApp Server works with (docs/adr/0002): one of its own version, and no other. What the two tell each other changes
/// from version to version, what a price has in it included, so one of another version would show and save wrong figures
/// with nothing to say so.
/// </summary>
public static class AppVersionRules
{
    /// <summary>Refuses an app of another version than the server's, saying which PC is behind and what to run there.</summary>
    /// <param name="app">The version the app says it is; null from one made before apps said theirs, which is older than any server that asks.</param>
    public static void EnsureSame(string? app, string server)
    {
        if (app is not null && (app == server || (NumberOf(app) is { } number && number == NumberOf(server))))
        {
            return;
        }

        var versions = app is null
            ? $"This PC's ScheduleApp is older than ScheduleApp Server, which is {server}."
            : $"This PC has ScheduleApp {app}, and ScheduleApp Server is {server}.";
        var update = NumberOf(app) > NumberOf(server) ? $"version {app}'s setup on the server's PC" : $"version {server}'s setup on this PC";
        throw new BusinessRuleException($"{versions} They have to be the same version: run {update}.");
    }

    // Of three numbers, as setup's are: in development the app says 1.0, and the server 1.0.0. Null when it isn't one.
    private static Version? NumberOf(string? text) =>
        Version.TryParse(text, out var version) ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0)) : null;
}
