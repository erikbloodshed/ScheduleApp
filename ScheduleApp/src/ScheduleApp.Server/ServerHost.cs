using Microsoft.Extensions.Hosting.WindowsServices;
using Tinapayan.Shared.Core.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Infrastructure;
using ScheduleApp.Infrastructure.Services;
using ScheduleApp.Server.Backups;
using ScheduleApp.Server.Certificates;
using ScheduleApp.Server.Changes;
using ScheduleApp.Server.Discovery;
using ScheduleApp.Server.Endpoints;
using ScheduleApp.Server.Errors;
using ScheduleApp.Server.PunchClocks;
using ScheduleApp.Server.Sessions;
using ScheduleApp.UseCases;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server;

/// <summary>
/// ScheduleApp Server's host (docs/adr/0002, docs/plan/server.md): the database and the use cases behind HTTPS endpoints, each
/// request's session, and the failures as status codes. Built the same way by Program and by the tests' in-memory server
/// (Server.Tests). Run as a Windows service once installed, as a console app in development.
/// </summary>
public static class ServerHost
{
    /// <summary>The shop's server folder, where setup puts the service's settings, password file and certificate.</summary>
    public static string ServiceDataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ScheduleApp", "Server");

    /// <summary>Where the server keeps its certificate and log: ProgramData's for the service, the developer's own otherwise.</summary>
    public static string DataFolder(IConfiguration configuration) =>
        configuration["Server:DataFolder"]
        ?? (WindowsServiceHelpers.IsWindowsService()
            ? ServiceDataFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScheduleApp", "Server-dev"));

    /// <summary>
    /// Where the backups go: Backups:Folder, or else beside the data folder, so the service's are
    /// %ProgramData%\ScheduleApp\Backups, which only the service and administrators can reach (setup's KeepBackupsStep), and a
    /// server run by hand keeps its own in the developer's folder, apart from the shop's.
    /// </summary>
    public static string BackupsFolder(IConfiguration configuration) =>
        configuration["Backups:Folder"] ?? Path.GetFullPath(Path.Combine(DataFolder(configuration), "..", "Backups"));

    /// <summary>
    /// The server run until it's stopped. One stopped as it starts is then stopped like any other: by Windows, as setup puts
    /// a failed install back (docs/adr/0026) or while it waits for PostgreSQL, or by itself, with a database it can't make
    /// ready (DatabaseBeforeServing). Windows is told so before the program ends: it takes one that ends without a word for
    /// a crash, whose report keeps its files held a while, and starts it again.
    /// </summary>
    public static async Task RunAsync(IHost host)
    {
        await using var ending = (IAsyncDisposable)host;
        var stopping = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        try
        {
            await host.StartAsync();
        }
        catch (Exception) when (stopping.IsCancellationRequested)
        {
            // Stopped before it had started, the host having logged why: stopped below, as any other.
        }

        try
        {
            await host.WaitForShutdownAsync();
        }
        catch (OperationCanceledException)
        {
            // One of its services took longer to stop than it may: it ends all the same.
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506:Avoid excessive class coupling", Justification = "A composition root couples to everything it registers, by design.")]
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var settings = ServerCommands.SettingsIn(args);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = settings,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddJsonFile("server.json", optional: true);

        // The PC's own settings, which setup writes beside the certificate: the database's connection, with the
        // service's own password file. A run given its data folder (setup's, or a test copy of the server, docs/adr/0026)
        // reads that folder's, never the shop's.
        var givenDataFolder = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(settings).Build()["Server:DataFolder"];
        builder.Configuration.AddJsonFile(Path.Combine(givenDataFolder ?? ServiceDataFolder, "server.json"), optional: true);

        // What a run sets for itself (ConnectionStrings__Default, --Server:DataFolder) wins over both files.
        builder.Configuration.AddEnvironmentVariables();
        builder.Configuration.AddCommandLine(settings);
        builder.Host.UseWindowsService(options => options.ServiceName = "ScheduleAppServer");

        // The tests' in-memory server sets its own database and folders before anything reads them.
        configure?.Invoke(builder);
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.ConfigureHttpsDefaults(https =>
            https.ServerCertificate = ServerCertificate.LoadOrCreate(DataFolder(builder.Configuration))));

        var services = builder.Services;
        services.ConfigureHttpJsonOptions(json =>
        {
            json.SerializerOptions.TypeInfoResolverChain.Insert(0, WireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(1, StaffWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(2, AttendanceWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(3, PayrollWireJson.Default);
            json.SerializerOptions.TypeInfoResolverChain.Insert(4, SettingsWireJson.Default);
        });
        services.AddHttpContextAccessor();
        services.AddScheduleAppDatabase(builder.Configuration);
        services.AddBackups(builder.Configuration);
        services.AddSingleton<IDatabaseUpdater>(provider => new DatabaseUpdater(
            provider.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<ScheduleAppDbContext>>(),
            provider.GetRequiredService<DatabaseBackups>()));
        services.AddScheduleAppUseCases();
        services.AddCallers();
        services.AddSignalR().AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        services.AddSingleton<IChangeFeed, HubChangeFeed>();

        // Setup's question on the shop's network, answered by the service (docs/adr/0026).
        services.AddSingleton<DiscoveryResponder>();
        services.AddHostedService(provider => provider.GetRequiredService<DiscoveryResponder>());

        var clocks = ClockListening.Of(builder.Configuration);
        if (clocks is not null)
        {
            builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(clocks.Address, clocks.Port));
        }

        var app = builder.Build();
        if (clocks is not null)
        {
            app.UseClockListening(clocks);
        }

        app.UseApiErrors();
        app.UseStatusCodePages(async status =>
        {
            if (status.HttpContext.Response.StatusCode == StatusCodes.Status401Unauthorized)
            {
                await ApiErrors.WriteAsync(status.HttpContext, StatusCodes.Status401Unauthorized, new ApiError(NotSignedInException.EndedText, ApiErrorKind.NotSignedIn));
            }
        });
        app.UseAppVersionCheck();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapEndpoints();
        return app;
    }
}
