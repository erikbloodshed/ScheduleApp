using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// The app's DbContext factory, and its unit of work (IUnitOfWork). Outside <see cref="RunAsync"/> each context it makes
/// has a connection of its own, as AddDbContextFactory's would. Inside, every context made on that async flow, by any
/// repository, shares RunAsync's one connection and its transaction, and a repository's own transaction joins it
/// (JoinableTransactions.BeginOrJoinAsync), so the whole run commits or rolls back as one.
/// </summary>
/// <param name="connectionString">The database's, which names the program connecting unless it names one (<see cref="ServerConnections.Named"/>).</param>
/// <param name="writesLockKey">The app's writes' lock (JoinableTransactions).</param>
/// <typeparam name="TContext">The app's DbContext.</typeparam>
public abstract class TransactionDbContextFactory<TContext>(string connectionString, long writesLockKey) : IDbContextFactory<TContext>, IUnitOfWork
    where TContext : DbContext
{
    private readonly string _connectionString = ServerConnections.Named(connectionString);

    /// <summary>
    /// The transaction a run on this async flow holds. Static, so a factory made apart from the one running it (each test
    /// makes its own) joins it too; but only for the same database, which the backup tests' other databases aren't.
    /// </summary>
    private static readonly AsyncLocal<SharedTransaction?> Current = new();

    private DbContextOptions<TContext>? _options;

    /// <summary>The app's options for a context with a connection of its own on <paramref name="connectionString"/>.</summary>
    protected abstract DbContextOptions<TContext> OptionsFor(string connectionString);

    /// <summary>The app's options for a context on <paramref name="connection"/>, which a run shares.</summary>
    protected abstract DbContextOptions<TContext> OptionsFor(DbConnection connection);

    /// <summary>The app's context on <paramref name="options"/>.</summary>
    protected abstract TContext Create(DbContextOptions<TContext> options);

    public TContext CreateDbContext()
    {
        if (Shared() is not { } shared)
        {
            return Create(_options ??= OptionsFor(_connectionString));
        }

        var dbContext = Create(shared.Options);
        dbContext.Database.UseTransaction(shared.Transaction);
        return dbContext;
    }

    /// <summary>
    /// How many times a run is tried when PostgreSQL cancels it for a write beside it (<see cref="ServerConnections.IsCancelledForAnother"/>):
    /// the first, and two more.
    /// </summary>
    public const int Attempts = 3;

    /// <summary>
    /// Serializable: what a run numbers or works out, it has to as if nothing else were writing.
    /// A run PostgreSQL cancels because a transaction beside it got there first (Serializable's "could not serialize access",
    /// or a deadlock) is run again from the start, on a new connection, up to <see cref="Attempts"/> times: nothing it wrote
    /// was kept, and run again it sees what the other committed. So the work must do nothing but its repositories' calls,
    /// which copy what they're given rather than change it. A run inside a run isn't tried again
    /// itself: the outer one is.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await InTransactionAsync(work, IsolationLevel.Serializable, readOnly: false, cancellationToken);
            }
            catch (Exception exception) when (attempt < Attempts && Shared() is null && ServerConnections.IsCancelledForAnother(exception))
            {
                // A moment's wait, longer each time and never the same, so two runs that clashed don't clash again.
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(10, 50) * attempt), cancellationToken);
            }
        }
    }

    /// <summary>
    /// Repeatable Read and read only: PostgreSQL takes the snapshot at the first query and every later one reads from it,
    /// and such a transaction never fails for a write made beside it, nor makes one fail.
    /// </summary>
    public Task<T> ReadSnapshotAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken) =>
        InTransactionAsync(work, IsolationLevel.RepeatableRead, readOnly: true, cancellationToken);

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, IsolationLevel isolationLevel, bool readOnly, CancellationToken cancellationToken)
    {
        if (Shared() is not null)
        {
            return await work();
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        // A run that writes takes its turn (JoinableTransactions) before its transaction begins, not with its first
        // write: PostgreSQL takes a Serializable transaction's snapshot at its first statement, which the run's reads come
        // before, and from a snapshot taken before another writer committed the run would work a figure out from that
        // writer's inputs as they were, writing rows the other didn't, so nothing would refuse it. Held by the session, so the repositories' own take of it is granted at
        // once, and let go once the transaction has ended.
        if (!readOnly)
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_lock({writesLockKey})", cancellationToken);
        }

        try
        {
            await using var transaction = await connection.BeginTransactionAsync(isolationLevel, cancellationToken);
            if (readOnly)
            {
                await ExecuteAsync(connection, transaction, "SET TRANSACTION READ ONLY", cancellationToken);
            }

            // Set here, so it reaches the work, and gone again when this returns: an AsyncLocal set in an async method never
            // flows back out to its caller.
            Current.Value = new SharedTransaction(_connectionString, transaction, OptionsFor(connection));
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            if (!readOnly)
            {
                await LetGoOfWritesAsync(connection);
            }
        }
    }

    /// <summary>
    /// The writes' lock let go, the transaction over. A pooled connection that can't let go of it (broken, say) is closed
    /// rather than handed to the next run with the lock still held: the lock goes with the session.
    /// </summary>
    private async Task LetGoOfWritesAsync(NpgsqlConnection connection)
    {
        try
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({writesLockKey})", CancellationToken.None);
        }
        catch (Exception exception) when (exception is NpgsqlException or InvalidOperationException)
        {
            NpgsqlConnection.ClearPool(connection);
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private SharedTransaction? Shared() => Current.Value is { } shared && shared.ConnectionString == _connectionString ? shared : null;

    private sealed record SharedTransaction(string ConnectionString, DbTransaction Transaction, DbContextOptions<TContext> Options);
}
