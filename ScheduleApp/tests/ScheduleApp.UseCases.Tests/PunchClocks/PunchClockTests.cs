using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.PunchClocks;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.PunchClocks;

/// <summary>The push protocol's side of the server (PunchUploads), and IPunchClocks.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PunchClockTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private const string Upload = "7\t2026-06-01 08:00:01\t0\t15\t0\t0\t0\n8\t2026-06-01 08:01:02\t1\t1\r\nA1\t2026-06-01 08:02:00\t0\nnot a punch\n";

    [Test]
    public async Task Punches_sent_twice_are_kept_once_and_the_clock_is_told_how_many_were_read()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);
        var uploads = UseCase<PunchUploads>(services);
        uploads.Hello("CJIN1").Should().StartWith("GET OPTION FROM: CJIN1\r\nATTLOGStamp=0\r\n").And.EndWith("Encrypt=0\r\n");

        (await uploads.ReceiveAsync("CJIN1", "ATTLOG", Upload, Cancellation)).Should().Be("OK: 2\r\n");
        (await uploads.ReceiveAsync("cjin1", null, Upload, Cancellation)).Should().Be("OK: 2\r\n");

        uploads.Hello("CJIN1").Should().Contain("ATTLOGStamp=4\r\n");
        (await UseCase<IAttendanceQueries>(services).ListPunchesAsync(new(new(2026, 6, 1), new(2026, 6, 1)), Cancellation))
            .Select(p => (p.EmployeeId, p.PunchType, p.Source, p.DeviceSerialNumber)).Should()
            .Equal((7, 0, AttendanceLogSource.Adms, "CJIN1"), (8, 1, AttendanceLogSource.Adms, "CJIN1"));
        services.GetRequiredService<RecordedChanges>().Published.Should().Equal([(ChangeArea.Punches, 0L)], "the second time brought nothing new");
        var status = await UseCase<IPunchClocks>(services).GetStatusAsync(Cancellation);
        status.Clocks.Should().ContainSingle().Which.PunchesReceived.Should().Be(4);
        status.Activity.Select(a => a.Text).Should().Contain("Sent 2 punches, 2 new.").And.Contain("1 punch left out: the ID on the clock isn't a number.");
    }

    [Test]
    public async Task What_names_no_clock_is_refused_and_other_tables_arent_kept()
    {
        using var services = UseCasesAs(null);
        var uploads = UseCase<PunchUploads>(services);

        uploads.Hello(null).Should().Be("ERROR\r\n");
        uploads.Hello("a b\r\nInjected: 1").Should().Be("ERROR\r\n");
        (await uploads.ReceiveAsync(" ", "ATTLOG", Upload, Cancellation)).Should().Be("ERROR\r\n");
        (await uploads.ReceiveAsync("CJIN1", "OPERLOG", "USER PIN=1\tName=Juan\nUSER PIN=2\tName=Eva\n", Cancellation)).Should().Be("OK: 2\r\n");
        uploads.Hello("CJIN1").Should().Contain("OPERLOGStamp=2\r\n");
    }

    [Test]
    public async Task A_command_waits_until_its_clock_asks()
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var (uploads, desk) = (UseCase<PunchUploads>(services), UseCase<IPunchClocks>(services));
        var unknown = () => desk.SendAsync(new("CJIN1", ClockAction.Check), Cancellation);
        await unknown.Should().ThrowAsync<BusinessRuleException>().WithMessage("That punch clock hasn't connected*");
        await uploads.ReceiveAsync("CJIN1", "ATTLOG", Upload, Cancellation);

        await desk.SendAsync(new("CJIN1", ClockAction.SendPunches, new(2026, 6, 1), new(2026, 6, 2)), Cancellation);
        await desk.SendAsync(new("CJIN1", ClockAction.StartOver), Cancellation);

        uploads.NextCommand("CJIN1").Should().Be("C:1:DATA QUERY ATTLOG StartTime=2026-06-01 00:00:00\tEndTime=2026-06-02 23:59:59\r\n");
        uploads.NextCommand("CJIN1").Should().Be("C:2:CHECK\r\n");
        uploads.NextCommand("CJIN1").Should().Be("OK\r\n");
        uploads.NextCommand(null).Should().Be("OK\r\n");
        uploads.Hello("CJIN1").Should().Contain("ATTLOGStamp=0\r\n", "it starts over");
    }

    [Test]
    public async Task A_fetch_keeps_whats_new_for_who_may_change_the_punch_clocks()
    {
        void OneClock(IServiceCollection s) => s.AddSingleton<IPunchClockReader>(new Clock());
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.PunchClocks)]), replace: OneClock);
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.PunchClocks, edit: true)]), replace: OneClock);

        var refused = () => UseCase<IPunchClocks>(viewer).FetchAsync(Cancellation);

        await refused.Should().ThrowAsync<NoRightException>();
        (await UseCase<IPunchClocks>(clerk).FetchAsync(Cancellation)).Should().Be(new PunchClockFetch("MB560", "CJIN1", 2, 2, 1));
        (await UseCase<IPunchClocks>(clerk).FetchAsync(Cancellation)).Added.Should().Be(0);
    }

    private sealed class Clock : IPunchClockReader
    {
        public Task<PunchClockContents> ReadAsync(PunchClockSettings settings, CancellationToken cancellationToken) =>
            Task.FromResult(new PunchClockContents("MB560", "CJIN1", PunchLines.ReadUpload(Upload, "CJIN1")));
    }
}
