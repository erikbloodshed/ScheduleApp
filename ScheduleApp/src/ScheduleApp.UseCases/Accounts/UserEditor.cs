using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>Settings → Users, an administrator's alone (docs/adr/0004): the users, their rights, and their passwords.</summary>
public interface IUserEditor
{
    Task<IReadOnlyList<UserDetail>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds or saves a user; the user's id.</summary>
    Task<int> SaveAsync(UserSaveRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IUserEditor"/>
internal sealed class UserEditor(
    IUnitOfWork unitOfWork, IUserRepository users, ISessionRepository sessions, ICurrentUser current, TimeProvider clock, IChangeFeed changes) : IUserEditor
{
    public async Task<IReadOnlyList<UserDetail>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return [.. (await users.ListAsync(cancellationToken)).Select(Detail)];
    }

    public async Task<int> SaveAsync(UserSaveRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                await users.LockUsersAsync(cancellationToken);
                var user = request.Id == 0
                    ? new User()
                    : await users.FindAsync(request.Id, cancellationToken)
                        ?? throw new BusinessRuleException("That user isn't there any more. It may have been removed on another PC.");
                var name = UserRules.StoredUserName(request.UserName);
                if (request.Id != 0)
                {
                    SavedVersionRules.EnsureNotSavedSince(user.UserName, user.UpdatedAt, request.OpenedSavedAt);
                }

                if (await users.FindByUserNameAsync(name, cancellationToken) is { } named && named.Id != request.Id)
                {
                    throw new BusinessRuleException($"There's already a user named {named.UserName}.");
                }

                if (request.Id != 0 && user.IsAdministrator && user.IsActive && !(request.IsAdministrator && request.IsActive))
                {
                    UserRules.EnsureAnAdministratorRemains(await users.CountActiveAdministratorsAsync(user.Id, cancellationToken));
                }

                user.UserName = name;
                user.FullName = UserRules.StoredFullName(request.FullName);
                user.IsAdministrator = request.IsAdministrator;
                var wasActive = user.IsActive;
                user.IsActive = request.IsActive;
                user.Rights = AccessRules.Normalize(request.Rights.Select(right => new UserAccessRight
                {
                    Area = right.Area,
                    CanView = right.CanView,
                    CanEdit = right.CanEdit,
                }));
                if (request.NewPassword is { } password)
                {
                    (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = AccountPasswordRules.Hash(password);
                    user.PasswordChangedAt = clock.GetLocalNow().DateTime;
                }
                else if (request.Id == 0)
                {
                    throw new BusinessRuleException("Give the new user a password.");
                }

                var id = await users.SaveAsync(user, cancellationToken);
                if (wasActive && !user.IsActive)
                {
                    await sessions.EndAllOfAsync(id, clock.GetLocalNow().DateTime, cancellationToken);
                }

                return id;
            },
            cancellationToken);
        changes.Published(ChangeArea.Users, id);
        return id;
    }

    private static UserDetail Detail(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, user.IsActive,
            [.. AccessRules.Normalize(user.Rights).Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit))], user.UpdatedAt);
}
