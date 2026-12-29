using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Server;

/// <summary>
/// The commands ScheduleApp Server takes with no value (docs/plan/server.md). .NET's command line would read the argument after one as its
/// value: setup's "--update-database --Server:DataFolder=&lt;a test copy's&gt;" lost the folder, and updated the shop's
/// database instead of the test copy's.
/// </summary>
internal static class ServerCommands
{
    /// <summary>Prints the certificate's fingerprint.</summary>
    public const string Fingerprint = "--fingerprint";

    /// <summary>Gives the user named after it a new password.</summary>
    public const string ResetPassword = "--reset-password";

    private static readonly string[] All = [Fingerprint, DatabaseUpdateCommand.Switch];

    /// <summary>Whether <paramref name="args"/> ask for a command, which says what it did and stops, rather than for the server.</summary>
    public static bool IsAsked(string[] args) => args.Any(arg => arg == ResetPassword || All.Contains(arg, StringComparer.OrdinalIgnoreCase));

    /// <summary>The settings among <paramref name="args"/>: what's left without the commands, for .NET's command line to read.</summary>
    public static string[] SettingsIn(string[] args) => [.. args.Where(arg => !All.Contains(arg, StringComparer.OrdinalIgnoreCase))];
}
