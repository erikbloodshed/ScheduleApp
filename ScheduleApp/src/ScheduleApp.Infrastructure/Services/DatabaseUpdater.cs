using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;

namespace ScheduleApp.Infrastructure.Services;

/// <summary>
/// <see cref="IDatabaseUpdater"/> of ScheduleApp's database (PostgresUpdater). ScheduleApp Server runs it as it
/// starts, and --update-database runs it alone.
/// </summary>
public sealed class DatabaseUpdater(IDbContextFactory<ScheduleAppDbContext> dbContextFactory, IDatabaseBackups backups)
    : PostgresUpdater<ScheduleAppDbContext>(dbContextFactory, DatabaseBackups.App, backups);
