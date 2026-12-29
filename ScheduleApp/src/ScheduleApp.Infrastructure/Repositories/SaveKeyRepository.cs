using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="ISaveKeyRepository"/>
public sealed class SaveKeyRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : ISaveKeyRepository
{
    public async Task<SaveKey?> FindAsync(Guid key, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SaveKeys.AsNoTracking().SingleOrDefaultAsync(k => k.Key == key, cancellationToken);
    }

    public async Task KeepAsync(SaveKey key, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        key.SavedAt = dbContext.LocalNow();
        var past = key.SavedAt.AddDays(-SaveKey.KeptDays);
        await dbContext.SaveKeys.Where(k => k.Key == key.Key || k.SavedAt < past).ExecuteDeleteAsync(cancellationToken);
        dbContext.SaveKeys.Add(key);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
