using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Infrastructure.Repositories;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Persistence;

/// <summary>PunchRepository: a punch is kept once however often it's sent, and a day has one pairing.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PunchPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Eight = new(2026, 6, 1, 8, 0, 0);

    private PunchRepository Punches => new(CreateDbContextFactory(new TestClock(new(2026, 6, 2, 9, 0, 0))));

    private static AttendanceLog Punch(int pin, DateTime at, int type = 0, AttendanceLogSource source = AttendanceLogSource.Adms) =>
        new() { EmployeeId = pin, Timestamp = at, PunchType = type, Source = source, DeviceSerialNumber = source == AttendanceLogSource.Adms ? "CJIN1" : null };

    [Test]
    public async Task A_punch_sent_again_or_twice_at_once_is_kept_as_it_first_came()
    {
        (await Punches.AddNewAsync([Punch(7, Eight), Punch(7, Eight), Punch(7, Eight, type: 1)], Cancellation)).Should().Be(2);
        (await Punches.AddNewAsync([Punch(7, Eight, source: AttendanceLogSource.File), Punch(8, Eight)], Cancellation)).Should().Be(1);
        (await Punches.AddNewAsync([], Cancellation)).Should().Be(0);

        var kept = await Punches.ListAsync(Eight, Eight, [7], Cancellation);
        kept.Select(p => (p.PunchType, p.Source, p.DeviceSerialNumber, p.ImportedAt)).Should().BeEquivalentTo(new[]
        {
            (0, AttendanceLogSource.Adms, "CJIN1", new DateTime(2026, 6, 2, 9, 0, 0)),
            (1, AttendanceLogSource.Adms, "CJIN1", new DateTime(2026, 6, 2, 9, 0, 0)),
        });
    }

    [Test]
    public async Task Clocks_sending_the_same_punches_at_once_refuse_neither()
    {
        var many = Enumerable.Range(0, 2_000).Select(i => Eight.AddMinutes(i)).ToList();

        var added = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() =>
            Punches.AddNewAsync([.. (i % 2 == 0 ? many : Enumerable.Reverse(many)).Select(t => Punch(7, t))], Cancellation))));

        added.Sum().Should().Be(2_000);
    }

    [Test]
    public async Task Punches_are_read_by_time_for_whom_theyre_asked()
    {
        await Punches.AddNewAsync([Punch(8, Eight.AddHours(1)), Punch(7, Eight), Punch(999, Eight.AddHours(2)), Punch(7, Eight.AddDays(1))], Cancellation);

        (await Punches.ListAsync(Eight, Eight.AddHours(2), null, Cancellation)).Select(p => p.EmployeeId).Should().Equal(7, 8, 999);
        (await Punches.ListAsync(Eight, Eight.AddHours(2), [8, 7], Cancellation)).Select(p => p.EmployeeId).Should().Equal(7, 8);
        (await Punches.ListAsync(Eight, Eight.AddHours(2), [], Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_manual_entry_saved_again_keeps_when_it_was_first_made()
    {
        var id = await Punches.SaveManualAsync(new() { EmployeeId = 7, Timestamp = Eight, Reason = "Forgot", EnteredBy = "Ana" }, Cancellation);
        var later = new PunchRepository(CreateDbContextFactory(new TestClock(new(2026, 7, 1, 0, 0, 0))));

        await later.SaveManualAsync(new() { Id = id, EmployeeId = 7, Timestamp = Eight.AddMinutes(5), PunchType = 1, Reason = "Clock down", EnteredBy = "Ben" }, Cancellation);

        (await Punches.FindManualAsync(id, Cancellation)).Should().BeEquivalentTo(new ManualAttendanceLog
        {
            Id = id, EmployeeId = 7, Timestamp = Eight.AddMinutes(5), PunchType = 1, Reason = "Clock down", EnteredBy = "Ben", CreatedAt = new(2026, 6, 2, 9, 0, 0),
        });
        (await Punches.AddNewManualAsync(
            [new() { EmployeeId = 7, Timestamp = Eight.AddMinutes(5), PunchType = 1 }, new() { EmployeeId = 7, Timestamp = Eight, PunchType = 1 }], Cancellation)).Should().Be(1);
    }

    [Test]
    public async Task A_pairing_takes_the_place_of_the_days_last_one()
    {
        var day = new DateOnly(2026, 6, 1);
        await Punches.SavePairingAsync(
            new() { EmployeeId = 7, Date = day, EditedBy = "Ana", Slots = [new() { PunchId = 1, Role = PairingRole.In }, new() { PunchId = 2, Role = PairingRole.Out }] }, Cancellation);

        await Punches.SavePairingAsync(new() { EmployeeId = 7, Date = day, EditedBy = "Ben", Slots = [new() { PunchId = 3, IsManualPunch = true, SegmentIndex = 0 }] }, Cancellation);

        var kept = (await Punches.ListPairingsAsync(day, day, [7], Cancellation)).Should().ContainSingle().Subject;
        (kept.EditedBy, kept.Slots.Single().PunchId, kept.Slots.Single().IsManualPunch).Should().Be(("Ben", 3, true));
        await Punches.DeletePairingAsync(7, day, Cancellation);
        await using var db = CreateDbContext();
        (await db.Set<DayPunchPairingSlot>().CountAsync(Cancellation)).Should().Be(0);
    }
}
