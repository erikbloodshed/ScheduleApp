using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Tests.Fixtures;

namespace ScheduleApp.UseCases.Tests.Accounts;

/// <summary>IMyAccount and IServerSettings: a user's own password, and Settings' Sign-Ins.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MyAccountTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_password_is_changed_only_with_the_current_one()
    {
        var ben = await SeedUserAsync("ben");
        using var services = UseCasesAs(ben);
        using var anyone = UseCasesAs(null);
        var account = UseCase<IMyAccount>(services);

        var wrong = () => account.ChangePasswordAsync(new PasswordChange("not it at all", "a new password"), Cancellation);
        await wrong.Should().ThrowAsync<BusinessRuleException>().WithMessage("The current password isn't right.");

        await account.ChangePasswordAsync(new PasswordChange(TestPassword, "a new password"), Cancellation);
        var signedIn = await UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("ben", "a new password", "PC"), Cancellation);
        signedIn.User.Id.Should().Be(ben.Id);
    }

    [Test]
    public async Task An_administrator_sees_who_is_signed_in_where_and_can_end_a_session()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("ben");
        using var anyone = UseCasesAs(null);
        await UseCase<ISignIn>(anyone).SignInAsync(new SignInRequest("ben", TestPassword, "LINE-PC"), Cancellation);
        using var services = UseCasesAs(admin);
        var settings = UseCase<IServerSettings>(services);

        var session = (await settings.ListSessionsAsync(Cancellation)).Single();
        session.UserName.Should().Be("ben");
        session.PcName.Should().Be("LINE-PC");

        await settings.EndSessionAsync(session.Id, Cancellation);
        (await settings.ListSessionsAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task The_session_hours_and_auto_lock_are_kept_within_their_bounds()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin);
        var settings = UseCase<IServerSettings>(services);
        (await settings.GetSecurityAsync(Cancellation)).Should().Be(new SecuritySettingsDetail(12, 15), "no row reads as the defaults");

        await settings.SaveSecurityAsync(new SecuritySettingsDetail(8, 5), Cancellation);
        var tooLong = () => settings.SaveSecurityAsync(new SecuritySettingsDetail(200, 5), Cancellation);

        (await settings.GetSecurityAsync(Cancellation)).Should().Be(new SecuritySettingsDetail(8, 5));
        await tooLong.Should().ThrowAsync<BusinessRuleException>();
    }
}
