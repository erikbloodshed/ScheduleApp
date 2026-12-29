using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// The transaction a repository's write runs in: its own, or, inside a unit of work (IUnitOfWork.RunAsync), a part of
/// that one, which the repository commits and disposes as if it were its own while the unit of work decides.
/// <para>
/// Either way it takes the writes' lock first (a transaction-scoped advisory lock, its key the app's own), so writes
/// from two connections take turns: two PCs on one database, or a recalculation beside a save. At Read Committed, two that overlapped could
/// each work a figure out from the other's as they were before it committed, the one committing last storing one from stale
/// inputs that nothing would flag. Taken behind the first, the second reads what the first committed.
/// Every writer takes the one lock before it writes anything, so two can't each hold what the other waits for. A unit of
/// work that writes takes it before its transaction begins (TransactionDbContextFactory.RunAsync), so its snapshot
/// sees what the writer ahead of it committed; a read-only run (ReadSnapshotAsync) takes none and holds up nobody.
/// </para>
/// <para>
/// A transaction of a repository's own is always Read Committed, whatever the server's default: the lock is its first
/// statement, and at Repeatable Read or Serializable that statement fixes what the whole transaction reads before the lock
/// is granted, so it would read as of before the writer ahead of it. A write that needs Serializable goes in a unit of work
/// (IUnitOfWork.RunAsync), which takes the lock before it begins.
/// </para>
/// </summary>
public static class JoinableTransactions
{
    /// <param name="writesLockKey">The advisory lock every write transaction of the app holds from its first write until it ends: a key nothing else in the database takes.</param>
    public static async Task<IDbContextTransaction> BeginOrJoinAsync(DatabaseFacade database, long writesLockKey, CancellationToken cancellationToken) =>
        await LockingWritesAsync(
            database,
            database.CurrentTransaction is { } current
                ? new JoinedTransaction(current)
                : await database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken),
            writesLockKey,
            cancellationToken);

    /// <summary>
    /// <paramref name="transaction"/> once it holds the writes' lock, waiting for whichever transaction holds it to end.
    /// Taken again by a transaction that holds it already, it's held all the same (PostgreSQL counts it), and it's let go
    /// as the transaction commits or rolls back. A transaction that can't take it is let go of, its own or not.
    /// </summary>
    private static async Task<IDbContextTransaction> LockingWritesAsync(
        DatabaseFacade database, IDbContextTransaction transaction, long writesLockKey, CancellationToken cancellationToken)
    {
        try
        {
            await database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({writesLockKey})", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// A part in a unit of work's transaction: committing it commits nothing, and disposing it leaves the transaction open,
    /// so the unit of work commits it, or rolls it all back when anything in it throws.
    /// </summary>
    private sealed class JoinedTransaction(IDbContextTransaction joined) : IDbContextTransaction
    {
        public Guid TransactionId => joined.TransactionId;

        public void Commit()
        {
        }

        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        // Nothing rolls back by hand; a unit of work rolls back when its work throws, which is how a part should end it.
        public void Rollback() => throw new InvalidOperationException("A part of a unit of work rolls back by throwing.");

        public Task RollbackAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("A part of a unit of work rolls back by throwing.");

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
