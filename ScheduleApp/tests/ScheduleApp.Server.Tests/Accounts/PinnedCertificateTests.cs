using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Client.Accounts;
using ScheduleApp.Client.Connection;
using ScheduleApp.Server.Certificates;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Server.Tests.Accounts;

/// <summary>
/// HTTPS with the server's own certificate, pinned by each PC (docs/adr/0003): over a real socket on 127.0.0.1, a PC that
/// trusts no certificate yet is shown the server's fingerprint, one that trusts it gets through, and one that trusts another
/// is refused as a changed server.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PinnedCertificateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly string DataFolder = Path.Combine(Path.GetTempPath(), "scheduleapp-pinning-tests");

    private async Task<(WebApplication Server, Uri Address, string Fingerprint)> StartAsync()
    {
        var server = ServerHost.Build([], builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = ConnectionString,
            ["Server:DataFolder"] = DataFolder,
            ["Kestrel:Endpoints:Https:Url"] = "https://127.0.0.1:0",
        }));
        await server.StartAsync(Cancellation);
        var address = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(DataFolder));
        return (server, new Uri(address), fingerprint);
    }

    private static SignInClient ClientTrusting(Uri address, string? fingerprint)
    {
        var session = new SessionToken();
        return new SignInClient(new ServerConnection(new ServerOptions(address), new FixedTrust(fingerprint), session), session);
    }

    [Test]
    public async Task A_pc_that_trusts_no_certificate_yet_is_shown_the_servers_fingerprint()
    {
        var (server, address, fingerprint) = await StartAsync();
        await using var running = server;

        var asking = () => ClientTrusting(address, null).GetStatusAsync(Cancellation);

        var refused = await asking.Should().ThrowAsync<UntrustedServerException>();
        refused.Which.Fingerprint.Should().Be(fingerprint);
        refused.Which.WasPinned.Should().BeFalse();
    }

    [Test]
    public async Task A_pc_that_trusts_the_servers_certificate_gets_through()
    {
        var (server, address, fingerprint) = await StartAsync();
        await using var running = server;

        var status = await ClientTrusting(address, fingerprint.ToLowerInvariant().Replace(":", " ", StringComparison.Ordinal)).GetStatusAsync(Cancellation);

        status.NeedsFirstAdministrator.Should().BeTrue("a fingerprint is the same however it's typed");
    }

    [Test]
    public async Task A_pc_that_trusts_another_certificate_is_refused_as_a_changed_server()
    {
        var (server, address, _) = await StartAsync();
        await using var running = server;

        var asking = () => ClientTrusting(address, string.Join(':', Enumerable.Repeat("AB", 32))).GetStatusAsync(Cancellation);

        (await asking.Should().ThrowAsync<UntrustedServerException>()).Which.WasPinned.Should().BeTrue();
    }

    private sealed class FixedTrust(string? fingerprint) : IServerTrust
    {
        public string? TrustedFingerprint(Uri server) => fingerprint;

        public void Trust(Uri server, string fingerprint) => throw new NotSupportedException();
    }
}
