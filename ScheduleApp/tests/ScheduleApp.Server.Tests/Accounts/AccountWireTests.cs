using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Client.Connection;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Server.Tests.Accounts;

/// <summary>The accounts' use cases over the wire: each method's round trip, and each kind of failure coming back as itself.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class AccountWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task The_first_administrator_is_made_signed_in_and_then_manages_users()
    {
        using var office = NewPc();
        (await On<ISignIn>(office).GetStatusAsync(Cancellation)).NeedsFirstAdministrator.Should().BeTrue();

        var signedIn = await On<ISignIn>(office).CreateFirstAdministratorAsync(new FirstAdministratorRequest("ana", "Ana Cruz", TestPassword, "OFFICE"), Cancellation);
        var id = await On<IUserEditor>(office).SaveAsync(
            new UserSaveRequest(0, "ben", "Ben Reyes", false, true, [new AreaRight(AccessArea.Schedule, true, true)], TestPassword, null),
            Cancellation);

        signedIn.User.IsAdministrator.Should().BeTrue();
        (await On<IMyAccount>(office).GetAsync(Cancellation)).UserName.Should().Be("ana");
        (await On<IUserEditor>(office).ListAsync(Cancellation)).Select(u => u.UserName).Should().Equal("ana", "ben");
        id.Should().BePositive();
    }

    [Test]
    public async Task With_no_session_a_use_case_is_refused_as_not_signed_in()
    {
        using var pc = NewPc();

        var reading = () => On<IMyAccount>(pc).GetAsync(Cancellation);

        await reading.Should().ThrowAsync<NotSignedInException>().WithMessage(NotSignedInException.EndedText);
    }

    [Test]
    public async Task A_missing_right_comes_back_as_no_right()
    {
        await SeedUserAsync("ben");
        using var line = NewPc();
        await On<ISignIn>(line).SignInAsync(new SignInRequest("ben", TestPassword, "LINE"), Cancellation);

        var listing = () => On<IUserEditor>(line).ListAsync(Cancellation);

        await listing.Should().ThrowAsync<NoRightException>().WithMessage("Only an administrator can do that.");
    }

    [Test]
    public async Task A_rules_refusal_comes_back_in_its_own_words()
    {
        using var pc = NewPc();

        var signingIn = () => On<ISignIn>(pc).SignInAsync(new SignInRequest("nobody", "whatever1", "PC"), Cancellation);

        await signingIn.Should().ThrowAsync<BusinessRuleException>().WithMessage("That user name and password don't match an active user.");
    }

    [Test]
    public async Task A_session_ended_by_an_administrator_ends_on_its_pc_at_its_next_request()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("ben");
        using var office = NewPc();
        using var line = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        await On<ISignIn>(line).SignInAsync(new SignInRequest("ben", TestPassword, "LINE"), Cancellation);
        var ended = 0;
        On<SessionToken>(line).Ended += () => ended++;

        var bens = (await On<IServerSettings>(office).ListSessionsAsync(Cancellation)).Single(s => s.UserName == "ben");
        await On<IServerSettings>(office).EndSessionAsync(bens.Id, Cancellation);
        var reading = () => On<IMyAccount>(line).GetAsync(Cancellation);

        await reading.Should().ThrowAsync<NotSignedInException>();
        ended.Should().Be(1, "the app shows its sign-in panel");
    }

    [Test]
    public async Task Signing_out_ends_the_session_on_the_server()
    {
        await SeedUserAsync("ben");
        using var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest("ben", TestPassword, "PC"), Cancellation);

        await On<IMyAccount>(pc).SignOutAsync(Cancellation);

        await using var dbContext = CreateDbContext();
        dbContext.UserSessions.Single().EndedAt.Should().NotBeNull();
        On<SessionToken>(pc).Token.Should().BeNull();
    }

    [Test]
    public async Task Signing_in_again_on_a_pc_ends_the_sign_in_an_app_left_there()
    {
        await SeedUserAsync("ben");
        using var closed = NewPc();
        using var reopened = NewPc();
        await On<ISignIn>(closed).SignInAsync(new SignInRequest("ben", TestPassword, "LINE"), Cancellation);

        await On<ISignIn>(reopened).SignInAsync(new SignInRequest("ben", TestPassword, "LINE"), Cancellation);
        var readingOnTheOld = () => On<IMyAccount>(closed).GetAsync(Cancellation);

        await readingOnTheOld.Should().ThrowAsync<NotSignedInException>();
        (await On<IMyAccount>(reopened).GetAsync(Cancellation)).UserName.Should().Be("ben");
    }

    [Test]
    public async Task The_server_settings_go_and_come_back()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        using var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        var settings = On<IServerSettings>(office);

        await settings.SaveSecurityAsync(new SecuritySettingsDetail(10, 20), Cancellation);
        await On<IMyAccount>(office).ChangePasswordAsync(new PasswordChange(TestPassword, "another password"), Cancellation);

        (await settings.GetSecurityAsync(Cancellation)).Should().Be(new SecuritySettingsDetail(10, 20));
        (await settings.ListBackupsAsync(Cancellation)).Should().NotBeNull();
    }
}
