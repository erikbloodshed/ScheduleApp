using System.Net;
using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Client.Connection;
using ScheduleApp.Server.Endpoints;
using ScheduleApp.Server.Tests.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Server.Tests.Sessions;

/// <summary>
/// ScheduleApp Server answers only an app of its own version (docs/adr/0002): any other is refused before anything is read or saved, in
/// words it can show, one made before apps told their version among them. The shop's other apps, which tell none, call with
/// their keys as before (the price list's and production's own tests).
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class AppVersionWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    [Arguments("0.9.41", "run version {server}'s setup on this PC.")]
    [Arguments("99.0.1", "run version 99.0.1's setup on the server's PC.")]
    public async Task An_app_of_another_version_is_told_as_it_opens_which_pc_to_update(string version, string told)
    {
        using var pc = NewPc(version);

        var opening = () => On<ISignIn>(pc).GetStatusAsync(Cancellation);

        (await opening.Should().ThrowAsync<BusinessRuleException>())
            .Which.Message.Should().EndWith(told.Replace("{server}", StatusEndpoints.Version, StringComparison.Ordinal));
    }

    [Test]
    public async Task An_app_from_before_versions_were_told_is_asked_who_signs_in_and_refused_then_as_its_panel_shows_no_refusal_earlier()
    {
        await SeedUserAsync("ana", isAdministrator: true);
        using var old = NewCaller();

        var status = await old.GetAsync(new Uri("/api/v1/accounts/sign-in-status", UriKind.Relative), Cancellation);
        var signIn = await old.PostAsJsonAsync(
            "/api/v1/accounts/sign-in", new SignInRequest("ana", TestPassword, "STORE"), WireJson.Default.SignInRequest, Cancellation);

        status.StatusCode.Should().Be(HttpStatusCode.OK);
        signIn.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var refusal = await signIn.Content.ReadFromJsonAsync(WireJson.Default.ApiError, Cancellation);
        refusal!.Kind.Should().Be(ApiErrorKind.Rule, "every app shows a rule's refusal in its own words");
        refusal.Error.Should().StartWith("This PC's ScheduleApp is older than ScheduleApp Server");
    }

    [Test]
    public async Task An_app_left_open_as_the_server_is_updated_saves_nothing_more()
    {
        await SeedUserAsync("ana", isAdministrator: true);
        using var updated = NewPc();
        await On<ISignIn>(updated).SignInAsync(new SignInRequest("ana", TestPassword, "OFFICE"), Cancellation);
        using var leftOpen = NewPc("0.9.41");
        On<SessionToken>(leftOpen).Set(On<SessionToken>(updated).Token!);

        var saving = () => On<IUserEditor>(leftOpen).SaveAsync(new UserSaveRequest(0, "clerk", "Clerk", false, true, [], TestPassword, null), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("This PC has ScheduleApp 0.9.41, and ScheduleApp Server is*");
        (await On<IUserEditor>(updated).ListAsync(Cancellation)).Should().ContainSingle("the refused save made no user");
        On<SessionToken>(leftOpen).Token.Should().NotBeNull("what's typed stays on the screen, to be read, with no panel over it");
    }

    [Test]
    public async Task A_window_locked_as_the_server_is_updated_opens_to_its_users_password_and_is_answered_nothing_more()
    {
        await SeedUserAsync("ana", isAdministrator: true);
        using var locked = NewPc("0.9.41");

        var wrong = () => On<ISignIn>(locked).SignInAsync(new SignInRequest("ana", "not hers", "STORE"), Cancellation);
        (await wrong.Should().ThrowAsync<BusinessRuleException>()).Which.Message.Should().NotContain("version");
        var signedIn = await On<ISignIn>(locked).SignInAsync(new SignInRequest("ana", TestPassword, "STORE"), Cancellation);
        var asking = () => On<IUserEditor>(locked).ListAsync(Cancellation);

        signedIn.User.UserName.Should().Be("ana");
        await asking.Should().ThrowAsync<BusinessRuleException>().WithMessage("This PC has ScheduleApp 0.9.41, and ScheduleApp Server is*");
    }

    [Test]
    [Arguments("0.9.41")]
    [Arguments(null)]
    public async Task An_app_closed_to_be_updated_ends_its_session_whatever_version_it_says(string? version)
    {
        await SeedUserAsync("ana", isAdministrator: true);
        using var updated = NewPc();
        var token = (await On<ISignIn>(updated).SignInAsync(new SignInRequest("ana", TestPassword, "OFFICE"), Cancellation)).Token;
        using var closing = NewCaller();
        closing.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
        if (version is not null)
        {
            closing.DefaultRequestHeaders.Add(WireHeaders.AppVersion, version);
        }

        var signedOut = await closing.PostAsync(new Uri("/api/v1/accounts/me/sign-out", UriKind.Relative), content: null, Cancellation);

        signedOut.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var after = () => On<IMyAccount>(updated).GetAsync(Cancellation);
        await after.Should().ThrowAsync<NotSignedInException>("the session is over, for whoever has its token");
    }
}
