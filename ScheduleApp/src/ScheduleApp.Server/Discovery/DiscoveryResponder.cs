using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Hosting.WindowsServices;

namespace ScheduleApp.Server.Discovery;

/// <summary>
/// Answers setup's question on the shop's network (docs/adr/0026): a broadcast of 256 bytes on UDP port 5294 starting
/// <c>ScheduleApp?1</c> is answered with <c>ScheduleApp!1</c>, this PC's name and the HTTPS port, which is smaller, so
/// the server can't be used to multiply traffic. Anything else is ignored. Only the Windows service answers, unless
/// <c>Server:Discovery:Enabled</c> says otherwise; a port another program holds is logged and left.
/// </summary>
internal sealed partial class DiscoveryResponder(
    IConfiguration configuration,
    IServer server,
    IHostApplicationLifetime lifetime,
    ILogger<DiscoveryResponder> logger) : BackgroundService
{
    public const int DefaultPort = 5294;

    public const int RequestLength = 256;

    private const string Question = "ScheduleApp?1\n";

    private readonly TaskCompletionSource<int> listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The UDP port it answers on, once it does (the tests' port 0 is the system's choice).</summary>
    public Task<int> Listening => listening.Task;

    private bool Enabled => configuration.GetValue<bool?>("Server:Discovery:Enabled") ?? WindowsServiceHelpers.IsWindowsService();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!Enabled)
        {
            listening.TrySetCanceled(stoppingToken);
            return;
        }

        // The HTTPS port is known once Kestrel is listening.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using (lifetime.ApplicationStarted.Register(() => started.TrySetResult()))
        using (stoppingToken.Register(() => started.TrySetCanceled(stoppingToken)))
        {
            await started.Task;
        }

        var answer = Answer(Environment.MachineName, HttpsPort());
        var address = IPAddress.Parse(configuration["Server:Discovery:Address"] ?? IPAddress.Any.ToString());
        var port = configuration.GetValue("Server:Discovery:Port", DefaultPort);
        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(address, port));
        }
        catch (SocketException failure)
        {
            PortTaken(logger, port, failure.Message);
            listening.TrySetException(failure);
            return;
        }

        using (udp)
        {
            listening.TrySetResult(((IPEndPoint)udp.Client.LocalEndPoint!).Port);
            Answering(logger, ((IPEndPoint)udp.Client.LocalEndPoint!).Port);
            await AnswerAsync(udp, answer, stoppingToken);
        }
    }

    private static async Task AnswerAsync(UdpClient udp, byte[] answer, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            UdpReceiveResult received;
            try
            {
                received = await udp.ReceiveAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (SocketException)
            {
                // Windows reports a setup gone before its answer reached it as a failed receive: listen on.
                continue;
            }

            if (IsQuestion(received.Buffer))
            {
                try
                {
                    await udp.SendAsync(answer, received.RemoteEndPoint, stoppingToken);
                }
                catch (SocketException)
                {
                    // That setup's PC is unreachable: the next question is answered all the same.
                }
            }
        }
    }

    /// <summary>The question: exactly its length, starting with its words.</summary>
    internal static bool IsQuestion(byte[] request) =>
        request.Length == RequestLength && request.AsSpan().StartsWith(Encoding.ASCII.GetBytes(Question));

    internal static byte[] Answer(string pc, int httpsPort) =>
        Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"ScheduleApp!1\npc={pc}\nport={httpsPort}\n"));

    // The port of the HTTPS address Kestrel listens on (https://*:5294 as installed).
    private int HttpsPort() =>
        server.Features.Get<IServerAddressesFeature>()?.Addresses
            .Select(address => BindingAddress.Parse(address))
            .Where(binding => string.Equals(binding.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            .Select(binding => binding.Port)
            .FirstOrDefault(port => port > 0) is { } port and > 0 ? port : DefaultPort;

    [LoggerMessage(Level = LogLevel.Information, Message = "ScheduleApp Server answers setup's question on UDP port {Port}")]
    private static partial void Answering(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "ScheduleApp Server can't answer setup's question on UDP port {Port}, which another program may hold: {Reason}. Setups find it by its address instead.")]
    private static partial void PortTaken(ILogger logger, int port, string reason);
}
