namespace ScheduleApp.Setup.Servers;

/// <summary>Finds and checks ScheduleApp Servers (<see cref="ServerFinder"/>, <see cref="ServerProbe"/>): Setup.Tests has a fake.</summary>
public interface IServerLookup
{
    Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct);

    Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct);
}

/// <summary>The shop's network, as setup reaches it, on the install's own discovery port.</summary>
public sealed class NetworkServerLookup(int port) : IServerLookup
{
    public Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct) => ServerFinder.FindAsync(ct, port);

    public Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct) => ServerProbe.CheckAsync(address, trusted, ct);
}
