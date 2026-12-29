using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.PunchClocks;

namespace ScheduleApp.Server.Tests;

/// <summary>The punch clocks' own port (docs/adr/0018), on a server listening for real: it takes their punches, and nothing else answers there.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ClockPortTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_clock_reaches_its_own_paths_on_its_own_port_and_the_apps_are_on_the_other()
    {
        var port = FreePort();
        await using var server = ServerHost.Build([], builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = ConnectionString,
            ["Server:DataFolder"] = Path.Combine(Path.GetTempPath(), "scheduleapp-server-tests"),
            ["Backups:Folder"] = Path.Combine(Path.GetTempPath(), "scheduleapp-server-tests", "Backups"),
            ["Kestrel:Endpoints:Https:Url"] = $"https://127.0.0.1:{FreePort()}",
            ["PunchClocks:Address"] = "127.0.0.1",
            ["PunchClocks:Port"] = $"{port}",
        }));
        await server.StartAsync(Cancellation);
        using var clock = new HttpClient { BaseAddress = new($"http://127.0.0.1:{port}") };
        using var app = new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true })
        {
            BaseAddress = new(server.Urls.Single(u => u.StartsWith("https", StringComparison.Ordinal))),
        };

        (await clock.GetStringAsync("/iclock/cdata?SN=CJIN1&options=all", Cancellation)).Should().StartWith("GET OPTION FROM: CJIN1\r\n");
        using var sent = await clock.PostAsync("/iclock/cdata?SN=CJIN1&table=ATTLOG&Stamp=9999", new StringContent("7\t2026-06-01 08:00:01\t0\t15\t0\n"), Cancellation);
        (await sent.Content.ReadAsStringAsync(Cancellation)).Should().Be("OK: 1\r\n");
        sent.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");
        (await clock.GetStringAsync("/iclock/getrequest?SN=CJIN1", Cancellation)).Should().Be("OK\r\n");
        using var done = await clock.PostAsync("/iclock/devicecmd?SN=CJIN1", new StringContent("ID=1&Return=0&CMD=CHECK"), Cancellation);
        (await done.Content.ReadAsStringAsync(Cancellation)).Should().Be("OK\r\n");

        (await StatusOfAsync(clock, "/status")).Should().Be(HttpStatusCode.NotFound);
        (await StatusOfAsync(clock, "/api/v1/accounts/sign-in-status")).Should().Be(HttpStatusCode.NotFound);
        (await StatusOfAsync(app, "/iclock/ping")).Should().Be(HttpStatusCode.NotFound);
        (await StatusOfAsync(app, "/status")).Should().Be(HttpStatusCode.OK);
        server.Services.GetRequiredService<ConnectedClocks>().Status.Address.Should().Be($"127.0.0.1:{port}");
        await using var db = CreateDbContext();
        db.AttendanceLogs.Should().ContainSingle();
        await server.StopAsync(Cancellation);
    }

    private static async Task<HttpStatusCode> StatusOfAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Cancellation);
        return response.StatusCode;
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
