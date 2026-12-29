using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="ISessionRepository"/>
public sealed class SessionRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : ISessionRepository
{
    public async Task<long> AddAsync(UserSession session, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        dbContext.UserSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return session.Id;
    }

    public async Task<UserSession?> FindRunningAsync(byte[] tokenHash, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.UserSessions.AsNoTracking()
            .Include(s => s.User!).ThenInclude(u => u.Rights)
            .SingleOrDefaultAsync(
                s => s.TokenHash == tokenHash && s.EndedAt == null && s.EndsAt > now && s.User!.IsActive,
                cancellationToken);
    }

    public async Task TouchAsync(long id, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.UserSessions.Where(s => s.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.LastSeenAt, now), cancellationToken);
    }

    public async Task EndAsync(long id, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.UserSessions.Where(s => s.Id == id && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), cancellationToken);
    }

    public async Task EndAllOfAsync(int userId, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.UserSessions.Where(s => s.UserId == userId && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), cancellationToken);
    }

    public async Task EndAllOfOnPcAsync(int userId, string pcName, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.UserSessions.Where(s => s.UserId == userId && s.PcName == pcName && s.EndedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), cancellationToken);
    }

    public async Task<IReadOnlyList<UserSession>> ListRunningAsync(DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.UserSessions.AsNoTracking().Include(s => s.User)
            .Where(s => s.EndedAt == null && s.EndsAt > now)
            .OrderByDescending(s => s.LastSeenAt)
            .ToListAsync(cancellationToken);
    }
}
