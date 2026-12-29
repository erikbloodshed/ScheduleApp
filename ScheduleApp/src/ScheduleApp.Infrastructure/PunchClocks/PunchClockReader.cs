using System.Globalization;
using System.Net.Sockets;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Infrastructure.PunchClocks;

/// <inheritdoc cref="IPunchClockReader"/>
public sealed class PunchClockReader : IPunchClockReader
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    public async Task<PunchClockContents> ReadAsync(PunchClockSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Address.Length == 0)
        {
            throw new BusinessRuleException("There's no punch clock address yet: Settings → Punch Clock. The clock shows its own under Menu → Comm → Ethernet.");
        }

        try
        {
            using var session = new ClockSession(await OpenAsync(settings, cancellationToken), Patience);
            await session.ConnectAsync((uint)settings.CommKey, cancellationToken);
            try
            {
                var serial = await session.ReadOptionAsync("~SerialNumber", cancellationToken);
                var name = await session.ReadOptionAsync("~DeviceName", cancellationToken);
                return new(name, serial, PunchesOf(await session.ReadLogAsync(cancellationToken), serial));
            }
            finally
            {
                await session.DisconnectAsync();
            }
        }
        catch (Exception exception) when (exception is SocketException or IOException or TimeoutException)
        {
            throw new BusinessRuleException(
                $"The punch clock at {settings.Address}:{settings.Port} doesn't answer over {(settings.Transport == PunchClockTransport.Udp ? "UDP" : "TCP")}. "
                + "Check that it's on and connected, and its address in Settings → Punch Clock.");
        }
        catch (InvalidDataException exception)
        {
            throw new BusinessRuleException(exception.Message);
        }
    }

    private static async Task<IClockLine> OpenAsync(PunchClockSettings settings, CancellationToken cancellationToken)
    {
        if (settings.Transport == PunchClockTransport.Udp)
        {
            return new UdpClockLine(settings.Address, settings.Port);
        }

        try
        {
            return await OpenTcpAsync();
        }
        catch (Exception exception) when (exception is SocketException or TimeoutException)
        {
            // A clock that's been idle can miss the first try and answer the next at once.
            return await OpenTcpAsync();
        }

        async Task<IClockLine> OpenTcpAsync()
        {
            using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            giveUp.CancelAfter(Patience);
            try
            {
                return await TcpClockLine.OpenAsync(settings.Address, settings.Port, giveUp.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException();
            }
        }
    }

    private static ReadPunches PunchesOf(byte[] log, string serialNumber)
    {
        List<AttendanceLog> punches = [];
        var notANumber = 0;
        foreach (var (id, time, type) in ClockPackets.PunchesIn(log))
        {
            if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var pin))
            {
                notANumber++;
                continue;
            }

            punches.Add(new()
            {
                EmployeeId = pin, Timestamp = time, PunchType = type, Source = AttendanceLogSource.Network, DeviceSerialNumber = serialNumber.Length == 0 ? null : serialNumber,
            });
        }

        return new(punches, notANumber);
    }
}
