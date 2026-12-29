using System.Buffers.Binary;
using System.Net.Sockets;

namespace ScheduleApp.Infrastructure.PunchClocks;

/// <summary>A connection that carries whole packets to and from a punch clock.</summary>
internal interface IClockLine : IDisposable
{
    Task SendAsync(byte[] packet, CancellationToken cancellationToken);

    Task<byte[]> ReceiveAsync(CancellationToken cancellationToken);
}

/// <summary>Over UDP a packet is a datagram.</summary>
internal sealed class UdpClockLine : IClockLine
{
    private readonly UdpClient _udp;

    public UdpClockLine(string address, int port) => _udp = new UdpClient(address, port);

    public async Task SendAsync(byte[] packet, CancellationToken cancellationToken) => await _udp.SendAsync(packet, cancellationToken);

    public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken) => (await _udp.ReceiveAsync(cancellationToken)).Buffer;

    public void Dispose() => _udp.Dispose();
}

/// <summary>Over TCP a packet has four fixed bytes and its length before it.</summary>
internal sealed class TcpClockLine : IClockLine
{
    private const int PrefixLength = 8;

    // Far more than a clock sends in one packet (64 KB): a longer one is no packet at all.
    private const int LongestPacket = 16 * 1024 * 1024;

    private static readonly byte[] Mark = [0x50, 0x50, 0x82, 0x7D];

    private readonly TcpClient _client;

    private TcpClockLine(TcpClient client) => _client = client;

    public static async Task<TcpClockLine> OpenAsync(string address, int port, CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        try
        {
            await client.ConnectAsync(address, port, cancellationToken);
            return new(client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public async Task SendAsync(byte[] packet, CancellationToken cancellationToken)
    {
        var framed = new byte[PrefixLength + packet.Length];
        Mark.CopyTo(framed, 0);
        BinaryPrimitives.WriteInt32LittleEndian(framed.AsSpan(4), packet.Length);
        packet.CopyTo(framed, PrefixLength);
        await _client.GetStream().WriteAsync(framed, cancellationToken);
    }

    public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
    {
        var prefix = new byte[PrefixLength];
        await _client.GetStream().ReadExactlyAsync(prefix, cancellationToken);
        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix.AsSpan(4));
        if (!prefix.AsSpan(0, Mark.Length).SequenceEqual(Mark) || length is < 0 or > LongestPacket)
        {
            throw new InvalidDataException("What answered at that address isn't a punch clock.");
        }

        var packet = new byte[length];
        await _client.GetStream().ReadExactlyAsync(packet, cancellationToken);
        return packet;
    }

    public void Dispose() => _client.Dispose();
}
