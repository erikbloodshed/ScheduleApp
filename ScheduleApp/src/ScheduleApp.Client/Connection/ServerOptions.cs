using System.Reflection;
using ScheduleApp.UseCases.Status;

namespace ScheduleApp.Client.Connection;

/// <summary>
/// Which ScheduleApp Server the app talks to (docs/adr/0002): its address, from the install's installation.ini or the developer's
/// appsettings.json, and the certificate fingerprint the install pinned, if it did (docs/adr/0003).
/// </summary>
public sealed record ServerOptions(Uri Address, string? PinnedFingerprint = null)
{
    public const string DefaultAddress = "https://localhost:5294";

    /// <summary>
    /// The app's version, which each request says, as ScheduleApp Server answers only its own (docs/adr/0002): its program's, as
    /// Settings' About shows it. This library has another: a setup's build gives the app's version to its program alone.
    /// </summary>
    public string AppVersion { get; init; } = BuildVersion.Of(Assembly.GetEntryAssembly());

    /// <summary>What the screens call the server: its PC's name.</summary>
    public string Name => Address.Host;
}
