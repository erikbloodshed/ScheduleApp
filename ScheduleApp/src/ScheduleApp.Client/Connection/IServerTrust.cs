using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Client.Connection;

/// <summary>
/// The certificate fingerprint this PC trusts for a server (docs/adr/0003): the one the install pinned, or the one an
/// administrator accepted at the first connection, kept in the Windows user's view state.
/// </summary>
public interface IServerTrust
{
    /// <summary>The fingerprint trusted for <paramref name="server"/>; null when there's none yet.</summary>
    string? TrustedFingerprint(Uri server);

    void Trust(Uri server, string fingerprint);
}

/// <inheritdoc cref="IServerTrust"/>
public sealed class ViewStateServerTrust(IViewStateStore viewState, ServerOptions options) : IServerTrust
{
    private const string Key = "server-trust";

    public string? TrustedFingerprint(Uri server)
    {
        if (options.PinnedFingerprint is { Length: > 0 } pinned && SameServer(server, options.Address))
        {
            return pinned;
        }

        return Entries().FirstOrDefault(entry => entry.Server == Plain(server)).Fingerprint;
    }

    public void Trust(Uri server, string fingerprint) =>
        viewState.WriteList(Key, [.. Entries().Where(entry => entry.Server != Plain(server))
            .Append((Server: Plain(server), Fingerprint: fingerprint))
            .Select(entry => $"{entry.Server} {entry.Fingerprint}")]);

    private IEnumerable<(string Server, string Fingerprint)> Entries() =>
        (viewState.ReadList(Key) ?? [])
            .Select(line => line.Split(' ', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => (Server: parts[0], Fingerprint: parts[1]));

    private static bool SameServer(Uri first, Uri second) => Plain(first) == Plain(second);

    private static string Plain(Uri server) => $"{server.Host.ToUpperInvariant()}:{server.Port}";

    /// <summary>Whether <paramref name="seen"/> is the fingerprint trusted for the server; false when none is.</summary>
    public static bool Matches(string? trusted, string seen) => FingerprintRules.Same(trusted, seen);
}
