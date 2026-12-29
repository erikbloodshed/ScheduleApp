using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// Finds the ScheduleApp Servers on the shop's network (docs/adr/0026): broadcasts <see cref="DiscoveryMessage"/>'s question from
/// every network card that's up, and to this PC itself, gathers the answers for a moment, then checks each server over
/// HTTPS. An answer only names a PC to try: what's trusted is the certificate's fingerprint, read by the check.
/// </summary>
public static class ServerFinder
{
    public static readonly TimeSpan ListenFor = TimeSpan.FromSeconds(1.5);

    /// <summary>The servers found and checked, by name, each once.</summary>
    /// <param name="only">Asks this address alone, from it, rather than the whole network: the tests' 127.0.0.1.</param>
    public static async Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct, int port = DiscoveryMessage.Port, IPAddress? only = null)
    {
        var answers = await AskAsync(port, ListenFor, ct, only).ConfigureAwait(false);
        var checks = await Task.WhenAll(answers.Select(answer => CheckAsync(answer, ct))).ConfigureAwait(false);
        return [.. checks.OrderBy(check => check.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The servers that answered: each PC's name and HTTPS port, and the addresses it answered from.</summary>
    public static async Task<IReadOnlyList<Answer>> AskAsync(int port, TimeSpan listenFor, CancellationToken ct, IPAddress? only = null)
    {
        var found = new Dictionary<string, Answer>(StringComparer.OrdinalIgnoreCase);
        using var udp = new UdpClient(new IPEndPoint(only ?? IPAddress.Any, 0)) { EnableBroadcast = only is null };
        var request = DiscoveryMessage.Request();
        foreach (var target in only is null ? Targets(port) : [new IPEndPoint(only, port)])
        {
            try
            {
                await udp.SendAsync(request, request.Length, target).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                // A card that can't send (unplugged since it was listed): the others still ask.
            }
        }

        var until = DateTime.UtcNow + listenFor;
        while (!ct.IsCancellationRequested && until - DateTime.UtcNow is var left && left > TimeSpan.Zero)
        {
            var receiving = udp.ReceiveAsync();
            var waited = await Task.WhenAny(receiving, Task.Delay(left, ct)).ConfigureAwait(false);
            if (waited != receiving)
            {
                // The socket's closed on leaving, which ends the receive; its failure is observed here.
                _ = receiving.ContinueWith(failed => failed.Exception, TaskScheduler.Default);
                break;
            }

            UdpReceiveResult received;
            try
            {
                received = await receiving.ConfigureAwait(false);
            }
            catch (SocketException)
            {
                // Windows reports an ICMP "port unreachable" from one target as a failed receive: listen on.
                continue;
            }

            // A server on several networks, or on this PC, answers each question that reached it.
            if (DiscoveryMessage.ParseAnswer(received.Buffer, received.Buffer.Length) is var (pc, httpsPort))
            {
                var from = received.RemoteEndPoint.Address;
                found[pc] = found.TryGetValue(pc, out var earlier) && earlier.Port == httpsPort
                    ? earlier with { From = [.. earlier.From.Union([from])] }
                    : new Answer(pc, httpsPort, [from]);
            }
        }

        return [.. found.Values];
    }

    /// <summary>A server's answer: its PC's name, its HTTPS port, and the addresses its answers came from.</summary>
    public sealed record Answer(string Pc, int Port, IReadOnlyList<IPAddress> From);

    // By its PC's name first, as the app will reach it; by an address it answered from when the name doesn't resolve.
    private static async Task<ServerCheck> CheckAsync(Answer answer, CancellationToken ct)
    {
        var byName = await ServerProbe.CheckAsync(ServerAddressRules.ForPc(answer.Pc, answer.Port), null, ct).ConfigureAwait(false);
        if (byName.Answered)
        {
            return byName with { Name = answer.Pc };
        }

        foreach (var from in answer.From)
        {
            var byAddress = await ServerProbe.CheckAsync(ServerAddressRules.ForPc(from.ToString(), answer.Port), null, ct).ConfigureAwait(false);
            if (byAddress.Answered)
            {
                return byAddress with { Name = answer.Pc };
            }
        }

        return byName with { Name = answer.Pc };
    }

    // Everywhere a server may hear: the network's broadcast, each IPv4 card's own subnet's, and this PC.
    private static IEnumerable<IPEndPoint> Targets(int port)
    {
        var addresses = new HashSet<IPAddress> { IPAddress.Broadcast, IPAddress.Loopback };
        foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            foreach (var unicast in card.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && unicast.IPv4Mask is { } mask)
                {
                    addresses.Add(SubnetBroadcast(unicast.Address, mask));
                }
            }
        }

        return addresses.Select(address => new IPEndPoint(address, port));
    }

    internal static IPAddress SubnetBroadcast(IPAddress address, IPAddress mask)
    {
        var bytes = address.GetAddressBytes();
        var maskBytes = mask.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(bytes[i] | ~maskBytes[i]);
        }

        return new IPAddress(bytes);
    }
}
