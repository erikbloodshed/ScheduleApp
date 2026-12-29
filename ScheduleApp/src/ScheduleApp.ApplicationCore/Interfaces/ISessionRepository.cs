using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Interfaces;

/// <summary>The sign-ins (docs/plan/server.md).</summary>
public interface ISessionRepository
{
    Task<long> AddAsync(UserSession session, CancellationToken cancellationToken);

    /// <summary>The running session with that token's hash, with its user and their rights; null when there's none.</summary>
    Task<UserSession?> FindRunningAsync(byte[] tokenHash, DateTime now, CancellationToken cancellationToken);

    /// <summary>Moves a session's last-seen time on.</summary>
    Task TouchAsync(long id, DateTime now, CancellationToken cancellationToken);

    /// <summary>Ends a session; one already ended is left as it is.</summary>
    Task EndAsync(long id, DateTime now, CancellationToken cancellationToken);

    /// <summary>Ends every running session of a user.</summary>
    Task EndAllOfAsync(int userId, DateTime now, CancellationToken cancellationToken);

    /// <summary>Ends every running session of a user on one PC, by the name it signed in with.</summary>
    Task EndAllOfOnPcAsync(int userId, string pcName, DateTime now, CancellationToken cancellationToken);

    /// <summary>Every running session, with its user, latest seen first.</summary>
    Task<IReadOnlyList<UserSession>> ListRunningAsync(DateTime now, CancellationToken cancellationToken);
}
