using System.Buffers.Binary;
using System.Text;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Infrastructure.PunchClocks;

/// <summary>A conversation with a punch clock: signed in with its comm key, one question at a time.</summary>
internal sealed class ClockSession(IClockLine line, TimeSpan patience) : IDisposable
{
    private ushort _session;
    private ushort _lastReply = ushort.MaxValue - 1;

    public async Task ConnectAsync(uint commKey, CancellationToken cancellationToken)
    {
        var answer = await AskAsync(ClockCommand.Connect, [], cancellationToken);
        _session = answer.Session;
        if (answer.Command == ClockCommand.NotAuthenticated)
        {
            answer = await AskAsync(ClockCommand.Authenticate, ClockPackets.KeyFor(commKey, _session), cancellationToken);
            if (answer.Command != ClockCommand.Ok)
            {
                throw new BusinessRuleException("The punch clock refused the comm key in Settings. The clock has its own under Menu → Comm.");
            }
        }

        if (answer.Command != ClockCommand.Ok)
        {
            throw new InvalidDataException($"The punch clock refused the connection ({(int)answer.Command}).");
        }
    }

    /// <summary>One of the clock's options, such as "~SerialNumber"; empty when it has none of that name.</summary>
    public async Task<string> ReadOptionAsync(string name, CancellationToken cancellationToken)
    {
        var answer = await AskAsync(ClockCommand.ReadOption, Encoding.ASCII.GetBytes(name + "\0"), cancellationToken);
        var text = answer.Command == ClockCommand.Ok ? Encoding.ASCII.GetString(answer.Payload).TrimEnd('\0') : string.Empty;
        return text[(text.IndexOf('=', StringComparison.Ordinal) + 1)..];
    }

    /// <summary>The clock's log as it's sent, for <see cref="ClockPackets.PunchesIn"/>; empty when it has no punch.</summary>
    public async Task<byte[]> ReadLogAsync(CancellationToken cancellationToken)
    {
        var answer = await AskAsync(ClockCommand.ReadPunches, [], cancellationToken);
        if (answer.Command is not (ClockCommand.PrepareData or ClockCommand.Data or ClockCommand.Ok))
        {
            throw new InvalidDataException($"The punch clock couldn't give its punches ({(int)answer.Command}).");
        }

        // How many bytes are coming, and the first of them.
        if (answer.Payload.Length < sizeof(uint)
            || BinaryPrimitives.ReadUInt32LittleEndian(answer.Payload) is var size && size is 0 or > int.MaxValue)
        {
            return [];
        }

        using var log = new MemoryStream();
        log.Write(answer.Payload.AsSpan(sizeof(uint)));
        var closed = false;
        while (log.Length < size && !closed)
        {
            var part = ClockPackets.Read(await ReceiveAsync(cancellationToken));
            closed = part.Command == ClockCommand.Ok;
            if (part.Command is ClockCommand.Data or ClockCommand.PrepareData)
            {
                log.Write(part.Payload);
            }
            else if (!closed)
            {
                throw new InvalidDataException($"The punch clock stopped partway through its punches ({(int)part.Command}).");
            }
        }

        // A clock that closes early has sent what it has; a later fetch brings the rest.
        await FinishAsync(closed, cancellationToken);
        return log.ToArray()[..(int)Math.Min(size, log.Length)];
    }

    /// <summary>Tells the clock it's done with; one that doesn't answer any more is left at that.</summary>
    public async Task DisconnectAsync()
    {
        try
        {
            await AskAsync(ClockCommand.Disconnect, [], CancellationToken.None);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or TimeoutException or System.Net.Sockets.SocketException)
        {
        }
    }

    public void Dispose() => line.Dispose();

    // The punches are all here: a clock that doesn't close its answer, as some don't, has still given them.
    private async Task FinishAsync(bool closed, CancellationToken cancellationToken)
    {
        try
        {
            if (!closed)
            {
                await ReceiveAsync(cancellationToken);
            }

            await AskAsync(ClockCommand.FreeData, [], cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or TimeoutException or System.Net.Sockets.SocketException)
        {
        }
    }

    private async Task<ClockAnswer> AskAsync(ClockCommand command, byte[] payload, CancellationToken cancellationToken)
    {
        await line.SendAsync(ClockPackets.Build(command, _session, _lastReply, payload), cancellationToken);
        var answer = ClockPackets.Read(await ReceiveAsync(cancellationToken));
        _lastReply = answer.Reply;
        return answer;
    }

    private Task<byte[]> ReceiveAsync(CancellationToken cancellationToken) => line.ReceiveAsync(cancellationToken).WaitAsync(patience, cancellationToken);
}
