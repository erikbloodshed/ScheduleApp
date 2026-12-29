using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// The server answered with a certificate this PC hasn't pinned (docs/adr/0003): its fingerprint, for an administrator to
/// compare with the one setup showed on the server's PC, before the PC trusts it.
/// </summary>
public sealed class UntrustedServerException : UnavailableException
{
    public UntrustedServerException()
    {
    }

    public UntrustedServerException(string message)
        : base(message)
    {
    }

    public UntrustedServerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UntrustedServerException(string server, string fingerprint, bool wasPinned)
        : base(wasPinned
            ? $"ScheduleApp Server at {server} isn't the one this PC trusts: its certificate has changed. Ask an administrator."
            : $"This PC doesn't know ScheduleApp Server at {server} yet.")
    {
        Server = server;
        Fingerprint = fingerprint;
        WasPinned = wasPinned;
    }

    public string Server { get; } = string.Empty;

    /// <summary>The certificate's SHA-256, as hex pairs joined by colons.</summary>
    public string Fingerprint { get; } = string.Empty;

    /// <summary>Whether this PC had pinned another certificate: a replaced one, not a first meeting.</summary>
    public bool WasPinned { get; }

    public override bool IsRejection => true;
}
