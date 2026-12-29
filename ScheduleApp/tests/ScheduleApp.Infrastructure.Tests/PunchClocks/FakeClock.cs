using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ScheduleApp.Infrastructure.PunchClocks;

namespace ScheduleApp.Infrastructure.Tests.PunchClocks;

/// <summary>A punch clock on this PC that answers as the shop's MB560-VL does over TCP, for one connection.</summary>
internal sealed class FakeClock : IAsyncDisposable
{
    private const ushort Session = 0x1234;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _serving;

    public FakeClock()
    {
        _listener.Start();
        _serving = ServeAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The comm key it asks for; null for none.</summary>
    public uint? CommKey { get; init; }

    /// <summary>What it has, as records of 49 bytes.</summary>
    public byte[] Records { get; init; } = [];

    /// <summary>How many bytes of its log go in a packet: a real one's 64 KB splits records too.</summary>
    public int PartLength { get; init; } = 100;

    public List<ClockCommand> Asked { get; } = [];

    public static byte[] Record(string id, DateTime at, byte type)
    {
        var record = new byte[ClockPackets.PunchLength];
        Encoding.ASCII.GetBytes(id).CopyTo(record, 0);
        record[24] = 15;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(25), Packed(at));
        record[29] = type;
        return record;
    }

    public static uint Packed(DateTime at) =>
        (uint)((((((at.Year - 2000) * 12) + at.Month - 1) * 31) + at.Day - 1) * 86400L) + (uint)at.TimeOfDay.TotalSeconds;

    public async ValueTask DisposeAsync()
    {
        _listener.Stop();
        try
        {
            await _serving;
        }
        catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    private async Task ServeAsync()
    {
        using var client = await _listener.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var allowed = false;
        while (true)
        {
            var prefix = new byte[8];
            await stream.ReadExactlyAsync(prefix);
            var packet = new byte[BinaryPrimitives.ReadInt32LittleEndian(prefix.AsSpan(4))];
            await stream.ReadExactlyAsync(packet);
            var asked = ClockPackets.Read(packet);
            Asked.Add(asked.Command);
            switch (asked.Command)
            {
                case ClockCommand.Connect:
                    allowed = CommKey is null;
                    await AnswerAsync(allowed ? ClockCommand.Ok : ClockCommand.NotAuthenticated, []);
                    break;
                case ClockCommand.Authenticate:
                    allowed = asked.Session == Session && asked.Payload.SequenceEqual(ClockPackets.KeyFor(CommKey!.Value, Session));
                    await AnswerAsync(allowed ? ClockCommand.Ok : ClockCommand.NotAuthenticated, []);
                    break;
                case ClockCommand.ReadOption:
                    var name = Encoding.ASCII.GetString(asked.Payload).TrimEnd('\0');
                    await AnswerAsync(ClockCommand.Ok, Encoding.ASCII.GetBytes($"{name}={(name == "~SerialNumber" ? "CJIN1" : "MB560-VL")}\0"));
                    break;
                case ClockCommand.ReadPunches when Records.Length == 0:
                    await AnswerAsync(ClockCommand.Ok, []);
                    break;
                case ClockCommand.ReadPunches:
                    var log = new byte[10 + Records.Length];
                    Records.CopyTo(log, 10);
                    var size = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(size, log.Length);
                    await AnswerAsync(ClockCommand.PrepareData, size);
                    foreach (var part in log.Chunk(PartLength))
                    {
                        await AnswerAsync(ClockCommand.Data, part);
                    }

                    await AnswerAsync(ClockCommand.Ok, []);
                    break;
                default:
                    await AnswerAsync(ClockCommand.Ok, []);
                    break;
            }

            async Task AnswerAsync(ClockCommand command, byte[] payload)
            {
                var answer = ClockPackets.Build(command, Session, (ushort)(asked.Reply - 1), payload);
                var framed = new byte[8 + answer.Length];
                new byte[] { 0x50, 0x50, 0x82, 0x7D }.CopyTo(framed, 0);
                BinaryPrimitives.WriteInt32LittleEndian(framed.AsSpan(4), answer.Length);
                answer.CopyTo(framed, 8);
                await stream.WriteAsync(framed);
            }
        }
    }
}
