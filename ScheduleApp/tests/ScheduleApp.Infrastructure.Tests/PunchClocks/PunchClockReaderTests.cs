using AwesomeAssertions;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.PunchClocks;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Infrastructure.Tests.PunchClocks;

/// <summary>PunchClockReader against a clock on this PC: its key, a log split across packets, and what isn't a clock. No database.</summary>
public class PunchClockReaderTests
{
    private static readonly DateTime Eight = new(2026, 6, 1, 8, 0, 5);

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static PunchClockSettings At(FakeClock clock, int commKey = 0) => new() { Address = "127.0.0.1", Port = clock.Port, CommKey = commKey };

    [Test]
    public async Task Every_punch_is_read_though_packets_split_them()
    {
        await using var clock = new FakeClock
        {
            Records = [.. Enumerable.Range(0, 50).SelectMany(i => FakeClock.Record($"{100 + i}", Eight.AddMinutes(i), (byte)(i % 2))), .. FakeClock.Record("A1", Eight, 0)],
        };

        var contents = await new PunchClockReader().ReadAsync(At(clock), Cancellation);

        (contents.Name, contents.SerialNumber, contents.Read.NotANumber).Should().Be(("MB560-VL", "CJIN1", 1));
        contents.Read.Punches.Select(p => (p.EmployeeId, p.Timestamp, p.PunchType, p.DeviceSerialNumber)).Should()
            .Equal(Enumerable.Range(0, 50).Select(i => (100 + i, Eight.AddMinutes(i), i % 2, (string?)"CJIN1")));
        clock.Asked.Should().EndWith([ClockCommand.FreeData, ClockCommand.Disconnect], "a clock takes few connections, so it's let go of");
    }

    [Test]
    public async Task A_clock_with_no_punch_gives_none()
    {
        await using var clock = new FakeClock();

        (await new PunchClockReader().ReadAsync(At(clock), Cancellation)).Read.Punches.Should().BeEmpty();
    }

    [Test]
    public async Task A_clock_with_a_comm_key_opens_to_it_and_to_no_other()
    {
        await using (var clock = new FakeClock { CommKey = 123456, Records = FakeClock.Record("7", Eight, 0) })
        {
            (await new PunchClockReader().ReadAsync(At(clock, 123456), Cancellation)).Read.Punches.Should().ContainSingle();
        }

        await using var refusing = new FakeClock { CommKey = 123456 };
        var wrong = () => new PunchClockReader().ReadAsync(At(refusing, 1), Cancellation);
        await wrong.Should().ThrowAsync<BusinessRuleException>().WithMessage("*comm key*");
    }

    [Test]
    public async Task A_clock_that_isnt_there_is_said_in_words_with_where_to_look()
    {
        int free;
        await using (var gone = new FakeClock())
        {
            free = gone.Port;
        }

        var reading = () => new PunchClockReader().ReadAsync(new PunchClockSettings { Address = "127.0.0.1", Port = free }, Cancellation);
        var nowhere = () => new PunchClockReader().ReadAsync(new PunchClockSettings(), Cancellation);

        await reading.Should().ThrowAsync<BusinessRuleException>().WithMessage($"The punch clock at 127.0.0.1:{free} doesn't answer over TCP.*");
        await nowhere.Should().ThrowAsync<BusinessRuleException>().WithMessage("There's no punch clock address yet*");
    }

    /// <summary>What the reader the shop ran before sent for these, byte for byte.</summary>
    [Test]
    public void A_packet_is_made_as_the_clock_expects()
    {
        Convert.ToHexString(ClockPackets.Build(ClockCommand.Connect, 0, 65534, [])).Should().Be("E80317FC00000000");
        ClockPackets.Read(ClockPackets.Build(ClockCommand.ReadOption, 0x1234, 7, [1, 2, 3])).Should().BeEquivalentTo(new { Command = ClockCommand.ReadOption, Session = 0x1234, Reply = 8 });
    }

    [Test]
    public void A_time_packed_by_the_clock_reads_as_it_was()
    {
        ClockPackets.TimeOf(FakeClock.Packed(new(2026, 12, 31, 23, 59, 58))).Should().Be(new DateTime(2026, 12, 31, 23, 59, 58));
        ClockPackets.TimeOf(FakeClock.Packed(new(2026, 1, 31, 0, 0, 0)) + (31 * 86400)).Should().BeNull("there's no February 31");
    }
}
