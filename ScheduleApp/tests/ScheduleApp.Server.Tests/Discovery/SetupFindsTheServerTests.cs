using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Server.Certificates;
using ScheduleApp.Server.Discovery;
using ScheduleApp.Server.Endpoints;
using ScheduleApp.Server.PunchClocks;
using ScheduleApp.Setup;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Server.Tests.Discovery;

/// <summary>
/// Setup finding ScheduleApp Server on the shop's network and checking it (docs/adr/0026), against the server itself on real
/// sockets: its HTTPS on 127.0.0.1 and its answer to setup's question on a UDP port of the system's choosing, on
/// 127.0.0.1 alone, so no test listens on the PC's network. Setup's question, answer and fingerprint must be the
/// server's own.
/// </summary>
public class SetupFindsTheServerTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static async Task<RunningServer> StartAsync()
    {
        var dataFolder = Path.Combine(Path.GetTempPath(), "scheduleapp-discovery-tests", Guid.NewGuid().ToString("N"));
        var app = ServerHost.Build([], builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Database=unused;Username=unused",
            ["Server:DataFolder"] = dataFolder,
            ["Kestrel:Endpoints:Https:Url"] = "https://127.0.0.1:0",
            ["Server:Discovery:Enabled"] = "true",
            ["Server:Discovery:Address"] = "127.0.0.1",
            ["Server:Discovery:Port"] = "0",
        }));
        await app.StartAsync(Cancellation);
        var https = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        var discoveryPort = await app.Services.GetRequiredService<DiscoveryResponder>().Listening.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(dataFolder));
        return new RunningServer(app, https.Port, discoveryPort, fingerprint);
    }

    private sealed record RunningServer(WebApplication App, int HttpsPort, int DiscoveryPort, string Fingerprint) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    [Test]
    public async Task Setup_finds_the_server_with_its_version_and_the_fingerprint_it_shows_itself()
    {
        await using var server = await StartAsync();

        var found = await ServerFinder.FindAsync(Cancellation, server.DiscoveryPort, IPAddress.Loopback);

        found.Should().ContainSingle();
        found[0].Answered.Should().BeTrue(found[0].Problem);
        found[0].Name.Should().Be(Environment.MachineName);
        found[0].Address.Should().EndWith($":{server.HttpsPort}");
        found[0].Version.Should().Be(StatusEndpoints.Version);
        found[0].Fingerprint.Should().Be(server.Fingerprint, "setup's fingerprint is the one Settings → Server Certificate and setup show");
    }

    [Test]
    public async Task A_server_checked_by_address_shows_its_version_and_fingerprint()
    {
        await using var server = await StartAsync();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{server.HttpsPort}", null, Cancellation);

        check.Answered.Should().BeTrue(check.Problem);
        check.Version.Should().Be(StatusEndpoints.Version);
        check.Fingerprint.Should().Be(server.Fingerprint);
    }

    [Test]
    public async Task A_server_with_another_certificate_than_the_one_trusted_isnt_taken()
    {
        await using var server = await StartAsync();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{server.HttpsPort}", string.Join(':', Enumerable.Repeat("AB", 32)), Cancellation);

        check.Answered.Should().BeFalse();
        check.Problem.Should().Contain("another certificate");
    }

    [Test]
    public async Task The_settings_setup_writes_are_the_ones_the_server_reads()
    {
        var dataFolder = Path.Combine(Path.GetTempPath(), "scheduleapp-discovery-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataFolder);
        await File.WriteAllTextAsync(Path.Combine(dataFolder, "server.json"),
            ServerSettings.WithClockPort(ServerSettings.Json(ScheduleAppInstall.ForTest("Test"), "scheduleapp_setuptest", 0), 8099), Cancellation);

        await using var app = ServerHost.Build([$"--Server:DataFolder={dataFolder}"]);

        app.Configuration["Kestrel:Endpoints:Https:Url"].Should().Be("https://*:5299");
        app.Configuration["Server:Discovery:Port"].Should().Be("5299");
        ClockListening.Of(app.Configuration)!.Port.Should().Be(8099);
        ServerSettings.In(await File.ReadAllTextAsync(Path.Combine(dataFolder, "server.json"), Cancellation)).Should().Be(("scheduleapp_setuptest", 8099));
    }

    [Test]
    public async Task An_address_where_nothing_answers_says_so()
    {
        using var unused = new TcpListener(IPAddress.Loopback, 0);
        unused.Start();
        var port = ((IPEndPoint)unused.LocalEndpoint).Port;
        unused.Stop();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{port}", null, Cancellation);

        check.Answered.Should().BeFalse();
        check.Problem.Should().StartWith($"No ScheduleApp Server answered at https://127.0.0.1:{port}");
    }

    [Test]
    public async Task Anything_but_setups_question_goes_unanswered()
    {
        await using var server = await StartAsync();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

        await udp.SendAsync("ScheduleApp?1\n"u8.ToArray(), new IPEndPoint(IPAddress.Loopback, server.DiscoveryPort), Cancellation);
        var receiving = udp.ReceiveAsync(Cancellation).AsTask();
        var answered = await Task.WhenAny(receiving, Task.Delay(500, Cancellation)) == receiving;

        answered.Should().BeFalse("only the 256 bytes of setup's question are answered, so an answer is never the larger");
    }
}
