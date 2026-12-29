using ScheduleApp.Client.Connection;
using ScheduleApp.Presentation.App;

namespace ScheduleApp.Components.Shared;

/// <summary>The screens' IServerLink over ScheduleApp.Client: the server's name, its pinned certificate, its sign-in's end.</summary>
public sealed class ServerLink : IServerLink, IDisposable
{
    private readonly ServerOptions _options;
    private readonly IServerTrust _trust;
    private readonly SessionToken _session;

    public ServerLink(ServerOptions options, IServerTrust trust, SessionToken session)
    {
        _options = options;
        _trust = trust;
        _session = session;
        _session.Ended += OnEnded;
    }

    public event Action? SessionEnded;

    public string ServerName => _options.Name;

    public string Address => _options.Address.GetLeftPart(UriPartial.Authority);

    public string? TrustedFingerprint => _trust.TrustedFingerprint(_options.Address);

    public void Trust(string fingerprint) => _trust.Trust(_options.Address, fingerprint);

    private void OnEnded() => SessionEnded?.Invoke();

    public void Dispose() => _session.Ended -= OnEnded;
}
