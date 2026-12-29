namespace ScheduleApp.UseCases.Status;

/// <summary>
/// What ScheduleApp Server answers at <c>/status</c>, with no session (docs/plan/server.md): which app it is, its version, and the
/// version of the wire's contract. Setup reads it; the app says its own version instead, and the server refuses any but
/// its own (docs/adr/0002).
/// </summary>
/// <param name="App">Always <see cref="AppName"/>: another app's server at the address is refused.</param>
/// <param name="Version">The server's own version, as its assembly says.</param>
/// <param name="ApiVersion">The wire's version, <see cref="CurrentApiVersion"/> for this build.</param>
public sealed record ServerStatus(string App, string Version, int ApiVersion)
{
    public const string AppName = "ScheduleApp";

    /// <summary>The wire's version: raised when a record loses or renames a member, which /api/v1 never does.</summary>
    public const int CurrentApiVersion = 1;
}
