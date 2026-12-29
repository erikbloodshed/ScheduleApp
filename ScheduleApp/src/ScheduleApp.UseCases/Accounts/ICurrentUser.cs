using ScheduleApp.Domain.Entities;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>
/// Who made the request a use case is serving (docs/adr/0004): on ScheduleApp Server, the session's user; in the tests, a test
/// user. A use case checks its rights against it (AccessRules) and records them on what it saves.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The signed-in user with their rights; throws NotSignedInException when there's none.</summary>
    User User { get; }

    /// <summary>The session the request came with; 0 when there's none (a test).</summary>
    long SessionId { get; }
}
