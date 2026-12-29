using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Client;
using ScheduleApp.Client.Changes;
using ScheduleApp.Client.Connection;
using ScheduleApp.Server.Endpoints;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Tests.Fixtures;

/// <summary>
/// ScheduleApp Server in memory on the project's database, and an app's side of the wire to it: each "PC" (<see cref="NewPc"/>) a
/// connection and a session of its own, its use cases ScheduleApp.Client's, as the app's are (docs/adr/0014).
/// </summary>
public abstract class WireTestBase(DatabaseFixtureBase fixture) : PersistenceTestBase(fixture)
{
    private WebApplication? _server;

    /// <summary>The server's settings beside the database's: its folders, and what a test sets for itself.</summary>
    protected virtual IReadOnlyDictionary<string, string?> ServerSettings { get; } = new Dictionary<string, string?>
    {
        ["Server:DataFolder"] = Path.Combine(Path.GetTempPath(), "scheduleapp-server-tests"),
        ["Backups:Folder"] = Path.Combine(Path.GetTempPath(), "scheduleapp-server-tests", "Backups"),
    };

    [Before(Test)]
    public async Task StartServerAsync()
    {
        _server = ServerHost.Build([], builder =>
        {
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(ServerSettings) { ["ConnectionStrings:Default"] = ConnectionString });
        });
        await _server.StartAsync(Cancellation);
    }

    [After(Test)]
    public async Task StopServerAsync()
    {
        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }
    }

    /// <summary>An app on a PC of its own: its own connection and session to the in-memory server.</summary>
    /// <param name="version">The version it says it is (docs/adr/0002); the server's own when none is given.</param>
    /// <param name="through">What its requests go through on the way, as a network that fails would be; nothing when none is given.</param>
    protected ServiceProvider NewPc(string? version = null, Func<HttpMessageHandler, HttpMessageHandler>? through = null)
    {
        var services = new ServiceCollection();
        var session = new SessionToken();
        services.AddSingleton(session);
        var options = new ServerOptions(new Uri("http://localhost")) { AppVersion = version ?? StatusEndpoints.Version };
        services.AddSingleton(new ServerConnection(options, session, through?.Invoke(NewServerHandler()) ?? NewServerHandler()));
        services.AddUseCaseClients();
        services.AddSingleton(provider => new ChangeFeedClient(provider.GetRequiredService<ServerConnection>(), session, NewServerHandler));
        return services.BuildServiceProvider();
    }

    /// <summary>A way to the in-memory server, in place of the network's.</summary>
    protected HttpMessageHandler NewServerHandler() => _server!.GetTestServer().CreateHandler();

    /// <summary>A caller that isn't the app as it is now: it says no version.</summary>
    protected HttpClient NewCaller() => _server!.GetTestServer().CreateClient();

    /// <summary>Has <paramref name="caller"/> say the server's version, as the app does: refused by the app's own endpoints then, it's for its key.</summary>
    protected static void SayTheServersVersion(HttpClient caller) => caller.DefaultRequestHeaders.Add(WireHeaders.AppVersion, StatusEndpoints.Version);

    protected static T On<T>(ServiceProvider pc)
        where T : notnull => pc.GetRequiredService<T>();
}
