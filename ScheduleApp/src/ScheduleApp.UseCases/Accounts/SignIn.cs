using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>
/// Signing in, with no session yet (docs/adr/0004, docs/plan/server.md): whether the server needs its first administrator,
/// making that one, and signing in. A refused sign-in says the same and takes as long whichever was wrong, so it tells
/// nobody which user names exist. A user is signed in once on each PC: signing in there again ends their earlier sign-in,
/// an app's that closed without signing out (the server out of reach as it closed, or the app ended by force).
/// </summary>
public interface ISignIn
{
    Task<SignInStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Makes the first administrator and signs them in; refused once the server has any user.</summary>
    Task<SignedIn> CreateFirstAdministratorAsync(FirstAdministratorRequest request, CancellationToken cancellationToken);

    Task<SignedIn> SignInAsync(SignInRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISignIn"/>
internal sealed class SignIn(
    IUnitOfWork unitOfWork,
    IUserRepository users,
    ISessionRepository sessions,
    ISecuritySettingsRepository settings,
    TimeProvider clock) : ISignIn
{
    public const string RefusedText = "That user name and password don't match an active user.";

    /// <summary>A hash of a password nobody has, to verify against when the user name isn't there, so a refusal takes as long.</summary>
    private static readonly (byte[] Hash, byte[] Salt, int Iterations) Decoy = AccountPasswordRules.Hash("no-such-user-" + Guid.NewGuid());

    public async Task<SignInStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        new(await users.CountAsync(cancellationToken) == 0);

    public Task<SignedIn> CreateFirstAdministratorAsync(FirstAdministratorRequest request, CancellationToken cancellationToken) =>
        unitOfWork.RunAsync(
            async () =>
            {
                await users.LockUsersAsync(cancellationToken);
                if (await users.CountAsync(cancellationToken) > 0)
                {
                    throw new BusinessRuleException("ScheduleApp Server already has its administrator: sign in instead.");
                }

                var (hash, salt, iterations) = AccountPasswordRules.Hash(request.Password);
                var user = new User
                {
                    UserName = UserRules.StoredUserName(request.UserName),
                    FullName = UserRules.StoredFullName(request.FullName),
                    PasswordHash = hash,
                    PasswordSalt = salt,
                    PasswordIterations = iterations,
                    PasswordChangedAt = LocalNow(),
                    IsAdministrator = true,
                    IsActive = true,
                };
                user.Id = await users.SaveAsync(user, cancellationToken);
                return await StartSessionAsync(user, request.PcName, cancellationToken);
            },
            cancellationToken);

    public async Task<SignedIn> SignInAsync(SignInRequest request, CancellationToken cancellationToken)
    {
        var user = string.IsNullOrWhiteSpace(request.UserName) ? null : await users.FindByUserNameAsync(request.UserName, cancellationToken);
        bool matches;
        if (user is { IsActive: true })
        {
            matches = PasswordRules.Verify(request.Password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations);
        }
        else
        {
            // Spends the time a real check would, then refuses.
            _ = PasswordRules.Verify(request.Password, Decoy.Hash, Decoy.Salt, Decoy.Iterations);
            matches = false;
        }

        if (!matches || user is null)
        {
            throw new BusinessRuleException(RefusedText);
        }

        return await unitOfWork.RunAsync(() => StartSessionAsync(user, request.PcName, cancellationToken), cancellationToken);
    }

    private async Task<SignedIn> StartSessionAsync(User user, string pcName, CancellationToken cancellationToken)
    {
        var security = await settings.GetAsync(cancellationToken);
        var token = SessionTokens.NewToken();
        var now = LocalNow();
        var pc = StoredPcName(pcName);
        await sessions.EndAllOfOnPcAsync(user.Id, pc, now, cancellationToken);
        await sessions.AddAsync(
            new UserSession
            {
                TokenHash = SessionTokens.HashOf(token),
                UserId = user.Id,
                PcName = pc,
                StartedAt = now,
                LastSeenAt = now,
                EndsAt = now.AddHours(security.SessionHours),
            },
            cancellationToken);
        return new SignedIn(token, Describe(user), security.AutoLockMinutes);
    }

    private DateTime LocalNow()
    {
        var now = clock.GetLocalNow().DateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    private static string StoredPcName(string? pcName)
    {
        var name = string.IsNullOrWhiteSpace(pcName) ? "(unnamed PC)" : pcName.Trim();
        return name.Length > UserSession.PcNameMaxLength ? name[..UserSession.PcNameMaxLength] : name;
    }

    /// <summary>A user as the wire carries them: an administrator with every right, anyone else with theirs.</summary>
    public static SignedInUser Describe(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, RightsOf(user));

    public static IReadOnlyList<AreaRight> RightsOf(User user) =>
        [.. Enum.GetValues<AccessArea>()
            .Select(area => new AreaRight(area, AccessRules.CanView(user, area), AccessRules.CanEdit(user, area)))
            .Where(right => right.CanView)];
}
