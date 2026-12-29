using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Testing.Screens;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Presentation.App;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Presentation.Tests.App;

/// <summary>
/// The sign-in panel's state (docs/adr/0004): what ScheduleApp Server says it needs, and a sign-in unlocking the window for the
/// user it signs in. The server stands in as a script of its answers: the wire's own tests are Server.Tests'.
/// </summary>
public class SignInStateTests
{
    private static readonly SignedInUser Ana = new(1, "ana", "Ana Cruz", true, []);

    private static (SignInState State, AppLock Lock, CurrentUserState Current, ScriptedServer Server) Make()
    {
        var server = new ScriptedServer();
        var appLock = new AppLock(new TestClock(new DateTime(2026, 12, 9, 8, 0, 0)));
        var current = new CurrentUserState();
        return (new SignInState(server, server, appLock, current, server, new LoggerConfiguration().CreateLogger()), appLock, current, server);
    }

    [Test]
    public Task An_empty_server_asks_for_its_first_administrator_who_then_has_the_window() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, current, server) = Make();
        server.NeedsFirstAdministrator = true;

        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.FirstAdministrator);
        (state.UserName, state.FullName, state.Password, state.Confirmation) = ("ana", "Ana Cruz", "correct horse", "correct horse");
        await state.CreateAdministratorCommand.ExecuteAsync();

        appLock.IsLocked.Should().BeFalse();
        current.User.Should().Be(Ana);
        state.Password.Should().BeEmpty("what was typed is cleared after every try");
    });

    [Test]
    public Task Two_passwords_that_differ_make_no_administrator() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, _, server) = Make();
        server.NeedsFirstAdministrator = true;
        await state.LoadCommand.ExecuteAsync();
        (state.UserName, state.FullName, state.Password, state.Confirmation) = ("ana", "Ana Cruz", "correct horse", "another one");

        await state.CreateAdministratorCommand.ExecuteAsync();

        appLock.IsLocked.Should().BeTrue();
        state.ErrorMessage.Should().StartWith("The two passwords aren't the same");
        server.Made.Should().Be(0);
    });

    [Test]
    public Task A_refused_sign_in_keeps_the_window_locked_and_says_why() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, _, server) = Make();
        server.Refusal = "That user name and password don't match an active user.";
        await state.LoadCommand.ExecuteAsync();
        (state.UserName, state.Password) = ("ana", "wrong one");

        await state.SignInCommand.ExecuteAsync();

        state.Step.Should().Be(SignInStep.SignIn);
        appLock.IsLocked.Should().BeTrue();
        state.ErrorMessage.Should().Be(server.Refusal);
    });

    [Test]
    public Task A_locked_window_asks_its_users_password_again() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, current, _) = Make();
        await state.LoadCommand.ExecuteAsync();
        (state.UserName, state.Password) = ("ana", "correct horse");
        await state.SignInCommand.ExecuteAsync();
        appLock.Lock();

        await state.LoadCommand.ExecuteAsync();

        state.Step.Should().Be(SignInStep.Unlock);
        state.UserName.Should().Be("ana");
        current.User.Should().Be(Ana, "the screens wait under the panel for the same user");
    });

    [Test]
    public Task An_unreachable_server_is_said_and_tried_again() => UiThread.RunAsync(async () =>
    {
        var (state, _, _, server) = Make();
        server.Unreachable = true;

        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.Unreachable);
        state.ErrorMessage.Should().Be(ServerUnreachableException.TextFor("office-pc"));

        server.Unreachable = false;
        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.SignIn);
    });

    [Test]
    public Task A_server_of_another_version_is_said_in_its_words_until_the_two_are_the_same() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, _, server) = Make();
        server.OtherVersion = "This PC has ScheduleApp 1.0.99, and ScheduleApp Server is 1.0.205.";

        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.OtherVersion);
        state.ErrorMessage.Should().Be(server.OtherVersion);
        appLock.IsLocked.Should().BeTrue();

        server.OtherVersion = null;
        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.SignIn);
        state.ErrorMessage.Should().BeNull();
    });

    [Test]
    public Task A_window_locked_over_someones_work_opens_to_their_password_with_a_server_of_another_version_too() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, _, server) = Make();
        await state.LoadCommand.ExecuteAsync();
        (state.UserName, state.Password) = ("ana", "correct horse");
        await state.SignInCommand.ExecuteAsync();
        appLock.Lock();
        server.OtherVersion = "This PC has ScheduleApp 1.0.99, and ScheduleApp Server is 1.0.205.";

        await state.LoadCommand.ExecuteAsync();
        (state.Step, state.UserName, state.ErrorMessage).Should().Be((SignInStep.Unlock, "ana", server.OtherVersion));

        state.Password = "correct horse";
        await state.SignInCommand.ExecuteAsync();
        appLock.IsLocked.Should().BeFalse("what was typed is there to be read, though it can't be saved");
    });

    [Test]
    public Task A_panel_open_since_before_the_server_was_updated_signs_nobody_in() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, current, server) = Make();
        await state.LoadCommand.ExecuteAsync();
        server.OtherVersion = "This PC has ScheduleApp 1.0.99, and ScheduleApp Server is 1.0.205.";
        (state.UserName, state.Password) = ("ana", "correct horse");

        await state.SignInCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(server.OtherVersion);
        (appLock.IsLocked, current.User).Should().Be((true, null));
    });

    [Test]
    public Task A_locked_windows_work_isnt_given_up_for_someone_else_the_server_would_refuse() => UiThread.RunAsync(async () =>
    {
        var (state, appLock, current, server) = Make();
        await state.LoadCommand.ExecuteAsync();
        (state.UserName, state.Password) = ("ana", "correct horse");
        await state.SignInCommand.ExecuteAsync();
        appLock.Lock();
        await state.LoadCommand.ExecuteAsync();
        server.OtherVersion = "This PC has ScheduleApp 1.0.99, and ScheduleApp Server is 1.0.205.";

        await state.SwitchUserCommand.ExecuteAsync();

        (state.Step, state.ErrorMessage).Should().Be((SignInStep.Unlock, server.OtherVersion));
        current.User.Should().Be(Ana, "what they typed waits under the panel for them");
    });

    [Test]
    public Task An_untrusted_server_shows_its_fingerprint_until_it_is_trusted() => UiThread.RunAsync(async () =>
    {
        var (state, _, _, server) = Make();
        server.UntrustedFingerprint = "AB:CD";

        await state.LoadCommand.ExecuteAsync();
        state.Step.Should().Be(SignInStep.TrustServer);
        state.Fingerprint.Should().Be("AB:CD");

        await state.TrustCommand.ExecuteAsync();
        server.Trusted.Should().Be("AB:CD");
        state.Step.Should().Be(SignInStep.SignIn);
    });

    /// <summary>ScheduleApp Server's answers, scripted, and the PC's line to it.</summary>
    private sealed class ScriptedServer : ISignIn, IMyAccount, IServerLink
    {
        public bool NeedsFirstAdministrator { get; set; }

        public string? Refusal { get; set; }

        public bool Unreachable { get; set; }

        public string? OtherVersion { get; set; }

        public string? UntrustedFingerprint { get; set; }

        public string? Trusted { get; private set; }

        public int Made { get; private set; }

        public string ServerName => "office-pc";

        public string Address => "https://office-pc:5294";

        public string? TrustedFingerprint => Trusted;

        public event Action? SessionEnded;

        public void Trust(string fingerprint)
        {
            Trusted = fingerprint;
            UntrustedFingerprint = null;
        }

        public Task<SignInStatus> GetStatusAsync(CancellationToken cancellationToken)
        {
            if (Unreachable)
            {
                throw new ServerUnreachableException(ServerUnreachableException.TextFor(ServerName));
            }

            if (OtherVersion is { } refusal)
            {
                throw new BusinessRuleException(refusal);
            }

            if (UntrustedFingerprint is { } fingerprint)
            {
                throw new UntrustedServerException(ServerName, fingerprint, wasPinned: false);
            }

            return Task.FromResult(new SignInStatus(NeedsFirstAdministrator));
        }

        public Task<SignedIn> CreateFirstAdministratorAsync(FirstAdministratorRequest request, CancellationToken cancellationToken)
        {
            Made++;
            NeedsFirstAdministrator = false;
            return Task.FromResult(new SignedIn("token", Ana, 15));
        }

        public Task<SignedIn> SignInAsync(SignInRequest request, CancellationToken cancellationToken) =>
            Refusal is { } refusal ? throw new BusinessRuleException(refusal) : Task.FromResult(new SignedIn("token", Ana, 15));

        public Task<SignedInUser> GetAsync(CancellationToken cancellationToken) => Task.FromResult(Ana);

        public Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SignOutAsync(CancellationToken cancellationToken)
        {
            SessionEnded?.Invoke();
            return Task.CompletedTask;
        }
    }
}
