using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Infrastructure.Services;

/// <summary>The app's DbContext factory, and its unit of work (TransactionDbContextFactory).</summary>
/// <param name="clock">The clock each context stamps saved times from (ScheduleAppDbContext.Clock): the system's by default.</param>
public sealed class SharedTransactionDbContextFactory(string connectionString, TimeProvider? clock = null)
    : TransactionDbContextFactory<ScheduleAppDbContext>(DatabaseSections.In(connectionString, ScheduleAppDbContext.Section), Transactions.WritesLockKey)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    protected override DbContextOptions<ScheduleAppDbContext> OptionsFor(string connectionString) => ScheduleAppDbContext.CreateOptions(connectionString);

    protected override DbContextOptions<ScheduleAppDbContext> OptionsFor(DbConnection connection) => ScheduleAppDbContext.CreateOptions(connection);

    protected override ScheduleAppDbContext Create(DbContextOptions<ScheduleAppDbContext> options) => new(options) { Clock = _clock };
}
