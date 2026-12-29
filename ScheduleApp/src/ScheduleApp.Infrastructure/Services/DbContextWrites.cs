using Microsoft.EntityFrameworkCore;

namespace ScheduleApp.Infrastructure.Services;

/// <summary>A repository's reads and writes on a context of its own, let go of after.</summary>
internal static class DbContextWrites
{
    public static async Task<T> ReadAsync<T>(
        this IDbContextFactory<ScheduleAppDbContext> dbContextFactory, Func<ScheduleAppDbContext, Task<T>> read, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await read(dbContext);
    }

    /// <summary>All or nothing, in the unit of work's transaction when there's one, with what was changed on the context saved last.</summary>
    public static async Task<T> WriteAsync<T>(
        this IDbContextFactory<ScheduleAppDbContext> dbContextFactory, Func<ScheduleAppDbContext, Task<T>> write, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var result = await write(dbContext);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
