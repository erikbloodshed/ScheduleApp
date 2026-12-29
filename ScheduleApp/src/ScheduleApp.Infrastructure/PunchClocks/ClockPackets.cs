using System.Buffers.Binary;
using System.Text;

namespace ScheduleApp.Infrastructure.PunchClocks;

/// <summary>
/// ZKTeco's own protocol, as its terminals speak it on port 4370: a packet is an 8-byte header (command, checksum, session,
/// reply number, each two bytes, the lowest first) and what goes with it. Over TCP, <see cref="TcpClockLine"/> puts
/// another 8 bytes before it. Checked against the shop's MB560-VL, its raw answers beside the attlog.dat it exports.
/// </summary>
internal static class ClockPackets
{
    public const int HeaderLength = 8;

    /// <summary>One punch as this clock sends it: other models are said to use 40 bytes.</summary>
    public const int PunchLength = 49;

    // The clock's own preamble to the punches: two sizes and a two-byte field.
    private const int PunchesStartAt = 10;

    private const int LargestReply = ushort.MaxValue;

    /// <summary>
    /// A packet to send. The checksum is of the header with the reply number before this one, and isn't worked out again once
    /// it's moved on: the clock ignores a packet made any other way.
    /// </summary>
    public static byte[] Build(ClockCommand command, ushort session, ushort lastReply, ReadOnlySpan<byte> payload)
    {
        var packet = new byte[HeaderLength + payload.Length];
        payload.CopyTo(packet.AsSpan(HeaderLength));
        WriteHeader(packet, command, 0, session, lastReply);
        WriteHeader(packet, command, ChecksumOf(packet), session, (ushort)((lastReply + 1) % LargestReply));
        return packet;
    }

    public static ClockAnswer Read(byte[] packet) =>
        packet.Length < HeaderLength
            ? throw new InvalidDataException("The punch clock's answer was cut short.")
            : new(
                (ClockCommand)BinaryPrimitives.ReadUInt16LittleEndian(packet),
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(4)),
                BinaryPrimitives.ReadUInt16LittleEndian(packet.AsSpan(6)),
                packet[HeaderLength..]);

    /// <summary>The ones' complement of the sum of the two-byte words, what's carried out added back in.</summary>
    public static ushort ChecksumOf(ReadOnlySpan<byte> data)
    {
        var sum = 0;
        for (var i = 0; i < data.Length; i += 2)
        {
            sum += i + 1 < data.Length ? data[i] | (data[i + 1] << 8) : data[i];
            sum = sum > LargestReply ? sum - LargestReply : sum;
        }

        return (ushort)(LargestReply - 1 - sum + (sum >= LargestReply ? LargestReply : 0));
    }

    /// <summary>A time as the clock packs it into 32 bits; null for one that's no time, as an unused record has.</summary>
    public static DateTime? TimeOf(uint packed)
    {
        var (second, minute, hour) = ((int)(packed % 60), (int)(packed / 60 % 60), (int)(packed / 3600 % 24));
        var days = packed / 86400;
        var (day, month, year) = ((int)(days % 31) + 1, (int)(days / 31 % 12) + 1, (int)(days / 372) + 2000);
        return day <= DateTime.DaysInMonth(year, month) ? new DateTime(year, month, day, hour, minute, second) : null;
    }

    /// <summary>
    /// The punches in what the clock sent of its log. Of each record's bytes: 0–23 the ID, 25–28 the time, 29 the type (24 is
    /// how they were recognised, by face or finger; the last two count the records).
    /// </summary>
    public static IEnumerable<(string Id, DateTime Time, byte Type)> PunchesIn(byte[] log)
    {
        for (var at = log.Length >= PunchesStartAt ? PunchesStartAt : 0; at + PunchLength <= log.Length; at += PunchLength)
        {
            if (TimeOf(BinaryPrimitives.ReadUInt32LittleEndian(log.AsSpan(at + 25))) is { } time)
            {
                yield return (Encoding.ASCII.GetString(log, at, 24).TrimEnd('\0', ' '), time, log[at + 29]);
            }
        }
    }

    /// <summary>What answers a clock that asks for its comm key: the key's bits turned about and mixed with the session.</summary>
    public static byte[] KeyFor(uint commKey, ushort session)
    {
        const byte Ticks = 50;
        uint turned = 0;
        for (var bit = 0; bit < 32; bit++)
        {
            turned = (turned << 1) | ((commKey >> bit) & 1);
        }

        var mixed = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(mixed, unchecked(turned + session));

        // ZKTeco's "ZKSO", with the two halves changed over; the third byte is the ticks alone.
        return [(byte)(mixed[2] ^ 'S' ^ Ticks), (byte)(mixed[3] ^ 'O' ^ Ticks), Ticks, (byte)(mixed[1] ^ 'K' ^ Ticks)];
    }

    private static void WriteHeader(Span<byte> packet, ClockCommand command, ushort checksum, ushort session, ushort reply)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(packet, (ushort)command);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[2..], checksum);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[4..], session);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[6..], reply);
    }
}

/// <summary>What's asked of a clock, and what it answers.</summary>
internal enum ClockCommand : ushort
{
    ReadOption = 11,
    ReadPunches = 13,
    Connect = 1000,
    Disconnect = 1001,
    Authenticate = 1102,

    /// <summary>The clock's: this many bytes are coming.</summary>
    PrepareData = 1500,

    /// <summary>The clock's: some of them.</summary>
    Data = 1501,

    /// <summary>Lets the clock drop what it had ready.</summary>
    FreeData = 1502,

    Ok = 2000,
    Error = 2001,
    NotAuthenticated = 2005,
}

internal readonly record struct ClockAnswer(ClockCommand Command, ushort Session, ushort Reply, byte[] Payload);
