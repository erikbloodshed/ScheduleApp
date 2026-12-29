using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ScheduleApp.Server.Tests;

/// <summary>
/// ServerHost's settings: what a run sets for itself wins over server.json, so a check can point at a scratch database; a
/// run given its data folder reads that folder's server.json, never the shop's, so setup's test copy of the server can't
/// reach the shop's database (docs/adr/0026); the backups go beside the data folder; a server stopped as it starts ends
/// as one stopped later, and one failing as it starts still fails.
/// </summary>
public class ServerHostTests
{
    [Test]
    public async Task The_command_line_wins_over_server_json()
    {
        await using var app = ServerHost.Build(["--ConnectionStrings:Default=Host=localhost;Database=scratch;Username=scheduleapp"]);

        app.Configuration.GetConnectionString("Default").Should().Contain("Database=scratch");
    }

    [Test]
    [Arguments(null)]
    [Arguments("--update-database")]
    [Arguments("--fingerprint")]
    public async Task A_given_data_folder_brings_its_own_server_json_and_never_the_shops(string? command)
    {
        var dataFolder = Path.Combine(Path.GetTempPath(), "scheduleapp-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataFolder);
        await File.WriteAllTextAsync(Path.Combine(dataFolder, "server.json"), """{ "Server": { "Marker": "the given folder's" } }""");

        // The command first, as setup gives it: a bare switch takes the argument after it as its value, unless it's told apart.
        string[] args = [.. command is null ? Array.Empty<string>() : [command], $"--Server:DataFolder={dataFolder}"];
        await using var app = ServerHost.Build(args);

        app.Configuration["Server:Marker"].Should().Be("the given folder's");
        JsonFilesRead(app.Configuration).Should().Contain(Path.GetFullPath(Path.Combine(dataFolder, "server.json")))
            .And.NotContain(Path.GetFullPath(Path.Combine(ServerHost.ServiceDataFolder, "server.json")));
    }

    [Test]
    public void The_backups_go_beside_the_data_folder_unless_told_where()
    {
        var root = Path.Combine(Path.GetTempPath(), "scheduleapp-host-tests");
        var beside = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:DataFolder"] = Path.Combine(root, "Server") })
            .Build();
        var told = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:DataFolder"] = Path.Combine(root, "Server"), ["Backups:Folder"] = Path.Combine(root, "Elsewhere") })
            .Build();

        ServerHost.BackupsFolder(beside).Should().Be(Path.GetFullPath(Path.Combine(root, "Backups")));
        ServerHost.BackupsFolder(told).Should().Be(Path.Combine(root, "Elsewhere"));
    }

    [Test]
    public async Task A_server_stopped_as_it_starts_ends_as_one_stopped_later()
    {
        var waiting = new WaitsToStart();
        using var host = HostWith(services => new StopsAsItStarts(services.GetRequiredService<IHostApplicationLifetime>()), _ => waiting);
        var stopped = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped;

        await ServerHost.RunAsync(host);

        waiting.WasCancelled.Should().BeTrue("the start was cancelled part-way, as Kestrel's is when Windows stops the service");
        stopped.IsCancellationRequested.Should().BeTrue("the service tells Windows it stopped once the host has, and one that ends without telling it is started again");
    }

    [Test]
    public async Task A_server_failing_as_it_starts_still_fails()
    {
        using var host = HostWith(_ => new FailsToStart());

        var run = () => ServerHost.RunAsync(host);

        await run.Should().ThrowAsync<InvalidOperationException>();
    }

    private static IHost HostWith(params Func<IServiceProvider, IHostedService>[] services)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        foreach (var service in services)
        {
            builder.Services.AddSingleton(service);
        }

        return builder.Build();
    }

    // Every JSON file the run's configuration reads, by its full path.
    private static IEnumerable<string> JsonFilesRead(IConfiguration configuration) =>
        ((IConfigurationRoot)configuration).Providers.OfType<FileConfigurationProvider>()
            .Select(file => file.Source.FileProvider is PhysicalFileProvider folder
                ? Path.GetFullPath(Path.Combine(folder.Root, file.Source.Path!))
                : file.Source.Path!);

    // Windows stopping the service as it starts: the stop asked for while the host is still starting its services.
    private sealed class StopsAsItStarts(IHostApplicationLifetime lifetime) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            lifetime.StopApplication();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // A service whose start takes a while, as Kestrel's binding does: cancelled by the stop.
    private sealed class WaitsToStart : IHostedService
    {
        public bool WasCancelled { get; private set; }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                WasCancelled = true;
                throw;
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FailsToStart : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("It can't start.");

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
