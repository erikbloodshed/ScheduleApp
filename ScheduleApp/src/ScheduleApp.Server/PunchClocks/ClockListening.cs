using System.Net;
using System.Net.Sockets;
using ScheduleApp.UseCases.PunchClocks;

namespace ScheduleApp.Server.PunchClocks;

/// <summary>
/// Where the punch clocks send their punches (docs/adr/0018): a port of its own, as a clock speaks plain HTTP and can't sign
/// in. Nothing but <see cref="ClockEndpoints"/> answers there, and those answer nowhere else.
/// </summary>
/// <param name="Port">PunchClocks:Port in the server's settings; none there, or 0, for a server that takes no uploads.</param>
internal sealed record ClockListening(IPAddress Address, int Port)
{
    public static ClockListening? Of(IConfiguration configuration) =>
        configuration.GetValue<int>("PunchClocks:Port") is > 0 and var port
            ? new(IPAddress.TryParse(configuration["PunchClocks:Address"], out var address) ? address : IPAddress.Any, port)
            : null;

    /// <summary>What to type into a clock as its server: this PC's address on the shop's network.</summary>
    public string Shown
    {
        get
        {
            var address = Address.Equals(IPAddress.Any)
                ? Array.Find(Dns.GetHostAddresses(Dns.GetHostName(), AddressFamily.InterNetwork), a => !IPAddress.IsLoopback(a)) ?? IPAddress.Loopback
                : Address;
            return $"{address}:{Port}";
        }
    }
}

internal static class ClockListeningPipeline
{
    /// <summary>Keeps the clocks' port and the app's apart: each path answers on its own alone.</summary>
    public static void UseClockListening(this WebApplication app, ClockListening clocks)
    {
        app.Services.GetRequiredService<ConnectedClocks>().Address = clocks.Shown;
        app.Use((context, next) =>
        {
            if (context.Connection.LocalPort == clocks.Port == context.Request.Path.StartsWithSegments(ClockEndpoints.Path, StringComparison.OrdinalIgnoreCase))
            {
                return next(context);
            }

            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        });
        app.MapPunchClocksUploads();
    }
}
