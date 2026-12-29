namespace ScheduleApp.Setup.Servers;

/// <summary>
/// What setup learned of the ScheduleApp Server at an address, read from its HTTPS answer at <c>/status</c> (docs/adr/0026): its
/// version and its certificate's fingerprint, or why it isn't one.
/// </summary>
/// <param name="Address">The address checked, as setup keeps it.</param>
/// <param name="Name">The server's PC, as it named itself or as the address names it.</param>
/// <param name="Problem">Why no ScheduleApp Server answered there, in words; null when one did.</param>
public sealed record ServerCheck(string Address, string Name, string? Version, string? Fingerprint, string? Problem)
{
    public bool Answered => Problem is null;

    public static ServerCheck Failed(string address, string problem) => new(address, NameIn(address), null, null, problem);

    /// <summary>The PC an address names: <c>office-pc</c> in <c>https://office-pc:5294</c>.</summary>
    public static string NameIn(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.Host : address;

    /// <summary>How the server is listed: its PC and version.</summary>
    public string Label => Version is null ? Name : $"{Name}, ScheduleApp Server {Version}";
}
