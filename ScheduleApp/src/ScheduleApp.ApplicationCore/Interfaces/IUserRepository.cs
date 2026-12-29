using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The users and their rights (docs/adr/0004).</summary>
public interface IUserRepository
{
    Task<int> CountAsync(CancellationToken cancellationToken);

    /// <summary>The user with their rights; null when there's none.</summary>
    Task<User?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>The user of that name, ignoring case, with their rights; null when there's none.</summary>
    Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken);

    /// <summary>Every user with their rights, by user name.</summary>
    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken);

    /// <summary>How many active administrators there are, not counting <paramref name="exceptUserId"/>.</summary>
    Task<int> CountActiveAdministratorsAsync(int exceptUserId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the user, or writes over the saved one with its id: its rights as given, every other right gone. Takes the
    /// users' table's lock first, so two saves can't each leave the other the last administrator.
    /// </summary>
    Task<int> SaveAsync(User user, CancellationToken cancellationToken);

    /// <summary>Takes the users' table's lock for the rest of the transaction.</summary>
    Task LockUsersAsync(CancellationToken cancellationToken);
}
