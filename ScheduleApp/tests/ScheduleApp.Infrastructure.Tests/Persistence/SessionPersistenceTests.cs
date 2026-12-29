using AwesomeAssertions;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Repositories;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Persistence;

/// <summary>SessionRepository: a sign-in runs until its time is up, it's ended, or its user is made inactive.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SessionPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Now = new(2026, 12, 9, 8, 0, 0);

    private async Task<(SessionRepository Sessions, long Id, byte[] Hash)> StartAsync(User user, DateTime endsAt, string pcName = "PC")
    {
        var sessions = new SessionRepository(CreateDbContextFactory());
        var hash = Enumerable.Range(0, UserSession.TokenHashLength).Select(i => (byte)(i + user.Id + (31 * pcName.Length))).ToArray();
        var id = await sessions.AddAsync(new UserSession { TokenHash = hash, UserId = user.Id, PcName = pcName, StartedAt = Now, LastSeenAt = Now, EndsAt = endsAt }, Cancellation);
        return (sessions, id, hash);
    }

    [Test]
    public async Task A_running_session_is_found_by_its_tokens_hash_with_its_user_and_rights()
    {
        var ben = await SeedUserAsync("ben", rights: [Right(Domain.Enums.AccessArea.Schedule)]);
        var (sessions, id, hash) = await StartAsync(ben, Now.AddHours(1));

        var found = await sessions.FindRunningAsync(hash, Now, Cancellation);

        found!.Id.Should().Be(id);
        found.User!.UserName.Should().Be("ben");
        found.User.Rights.Should().ContainSingle();
    }

    [Test]
    public async Task A_session_past_its_end_or_ended_or_of_an_inactive_user_isnt_running()
    {
        var ben = await SeedUserAsync("ben");
        var gone = await SeedUserAsync("gone", isActive: false);
        var (sessions, _, expired) = await StartAsync(ben, Now.AddMinutes(-1));
        var (_, endedId, ended) = await StartAsync(await SeedUserAsync("cy"), Now.AddHours(1));
        var (_, _, inactive) = await StartAsync(gone, Now.AddHours(1));
        await sessions.EndAsync(endedId, Now, Cancellation);

        (await sessions.FindRunningAsync(expired, Now, Cancellation)).Should().BeNull();
        (await sessions.FindRunningAsync(ended, Now, Cancellation)).Should().BeNull();
        (await sessions.FindRunningAsync(inactive, Now, Cancellation)).Should().BeNull();
    }

    [Test]
    public async Task Ending_a_users_sessions_on_a_pc_leaves_their_others_and_other_users_ones()
    {
        var ben = await SeedUserAsync("ben");
        var cy = await SeedUserAsync("cy");
        var (sessions, _, bensOnLine) = await StartAsync(ben, Now.AddHours(1), "LINE");
        var (_, _, bensInOffice) = await StartAsync(ben, Now.AddHours(1), "OFFICE");
        var (_, _, cysOnLine) = await StartAsync(cy, Now.AddHours(1), "LINE");

        await sessions.EndAllOfOnPcAsync(ben.Id, "LINE", Now, Cancellation);

        (await sessions.FindRunningAsync(bensOnLine, Now, Cancellation)).Should().BeNull();
        (await sessions.FindRunningAsync(bensInOffice, Now, Cancellation)).Should().NotBeNull();
        (await sessions.FindRunningAsync(cysOnLine, Now, Cancellation)).Should().NotBeNull();
    }

    [Test]
    public async Task Touching_a_session_moves_its_last_seen_time_on()
    {
        var (sessions, id, hash) = await StartAsync(await SeedUserAsync("ben"), Now.AddHours(1));

        await sessions.TouchAsync(id, Now.AddMinutes(5), Cancellation);

        (await sessions.FindRunningAsync(hash, Now.AddMinutes(5), Cancellation))!.LastSeenAt.Should().Be(Now.AddMinutes(5));
    }
}
