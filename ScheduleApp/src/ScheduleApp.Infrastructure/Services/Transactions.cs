using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Infrastructure.Services;

/// <summary>A repository's own transaction, which joins the unit of work's when there's one (JoinableTransactions).</summary>
public static class Transactions
{
    /// <summary>The advisory lock every write transaction holds from its first write until it ends: any key nothing else in the database takes ("SCHD").</summary>
    public const long WritesLockKey = 0x53434844;

    /// <summary>The unit of work's transaction, joined, or one begun at Read Committed, the writes' lock taken first.</summary>
    public static Task<IDbContextTransaction> BeginOrJoinTransactionAsync(this DatabaseFacade database, CancellationToken cancellationToken) =>
        JoinableTransactions.BeginOrJoinAsync(database, WritesLockKey, cancellationToken);
}
