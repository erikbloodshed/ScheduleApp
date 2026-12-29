using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Tests.Fixtures;

namespace ScheduleApp.UseCases.Tests.Accounts;

/// <summary>ISignIn: the first administrator, and signing in (docs/adr/0004).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SignInTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task An_empty_server_asks_for_its_first_administrator_who_is_signed_in_as_they_are_made()
    {
        using var services = UseCasesAs(null);
        var signIn = UseCase<ISignIn>(services);
        (await signIn.GetStatusAsync(Cancellation)).NeedsFirstAdministrator.Should().BeTrue();

        var signedIn = await signIn.CreateFirstAdministratorAsync(new FirstAdministratorRequest(" ana ", "Ana Cruz", TestPassword, "OFFICE-PC"), Cancellation);

        signedIn.Token.Should().NotBeNullOrWhiteSpace();
        signedIn.User.UserName.Should().Be("ana", "a user name is kept trimmed");
        signedIn.User.IsAdministrator.Should().BeTrue();
        (await signIn.GetStatusAsync(Cancellation)).NeedsFirstAdministrator.Should().BeFalse();
    }

    [Test]
    public async Task A_second_first_administrator_is_refused()
    {
        await SeedUserAsync("ana", isAdministrator: true);
        using var services = UseCasesAs(null);

        var making = () => UseCase<ISignIn>(services).CreateFirstAdministratorAsync(new FirstAdministratorRequest("ben", "Ben", TestPassword, "PC"), Cancellation);

        await making.Should().ThrowAsync<BusinessRuleException>().WithMessage("ScheduleApp Server already has its administrator*");
    }

    [Test]
    public async Task Signing_in_gives_a_session_and_the_users_rights()
    {
        await SeedUserAsync("ben", rights: [Right(Domain.Enums.AccessArea.Schedule, edit: true)]);
        using var services = UseCasesAs(null);

        var signedIn = await UseCase<ISignIn>(services).SignInAsync(new SignInRequest("BEN", TestPassword, "LINE-PC"), Cancellation);

        signedIn.User.UserName.Should().Be("ben", "a user name is found ignoring case");
        signedIn.User.Rights.Should().Equal(new AreaRight(Domain.Enums.AccessArea.Schedule, true, true));
        await using var dbContext = CreateDbContext();
        dbContext.UserSessions.Single().PcName.Should().Be("LINE-PC");
    }

    [Test]
    public async Task Signing_in_again_on_a_pc_ends_the_users_earlier_sign_in_there_and_no_other()
    {
        await SeedUserAsync("ben");
        await SeedUserAsync("cy");
        using var services = UseCasesAs(null);
        var signIn = UseCase<ISignIn>(services);
        await signIn.SignInAsync(new SignInRequest("ben", TestPassword, "LINE-PC"), Cancellation);
        await signIn.SignInAsync(new SignInRequest("ben", TestPassword, "OFFICE-PC"), Cancellation);
        await signIn.SignInAsync(new SignInRequest("cy", TestPassword, "LINE-PC"), Cancellation);

        await signIn.SignInAsync(new SignInRequest("ben", TestPassword, "LINE-PC"), Cancellation);

        await using var dbContext = CreateDbContext();
        dbContext.UserSessions.Where(s => s.EndedAt == null).OrderBy(s => s.Id).Select(s => s.User!.UserName + "@" + s.PcName)
            .Should().Equal("ben@OFFICE-PC", "cy@LINE-PC", "ben@LINE-PC");
    }

    [Test]
    [Arguments("ben", "wrong password")]
    [Arguments("nobody", "correct horse")]
    [Arguments("gone", "correct horse")]
    public async Task A_refused_sign_in_says_the_same_whichever_was_wrong(string userName, string password)
    {
        await SeedUserAsync("ben");
        await SeedUserAsync("gone", isActive: false);
        using var services = UseCasesAs(null);

        var signingIn = () => UseCase<ISignIn>(services).SignInAsync(new SignInRequest(userName, password, "PC"), Cancellation);

        await signingIn.Should().ThrowAsync<BusinessRuleException>().WithMessage("That user name and password don't match an active user.");
    }

    [Test]
    public async Task A_password_shorter_than_eight_characters_is_refused()
    {
        using var services = UseCasesAs(null);

        var making = () => UseCase<ISignIn>(services).CreateFirstAdministratorAsync(new FirstAdministratorRequest("ana", "Ana", "short", "PC"), Cancellation);

        await making.Should().ThrowAsync<BusinessRuleException>().WithMessage("The password must have at least 8 characters.");
    }
}
