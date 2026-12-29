using Microsoft.EntityFrameworkCore;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Repositories;

/// <inheritdoc cref="ISecuritySettingsRepository"/>
public sealed class SecuritySettingsRepository(IDbContextFactory<ScheduleAppDbContext> dbContextFactory) : ISecuritySettingsRepository
{
    public async Task<SecuritySettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SecuritySettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new SecuritySettings();
    }

    public async Task SaveAsync(SecuritySettings settings, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        settings.Id = SecuritySettings.SingletonId;
        if (await dbContext.SecuritySettings.AnyAsync(cancellationToken))
        {
            dbContext.SecuritySettings.Update(settings);
        }
        else
        {
            dbContext.SecuritySettings.Add(settings);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
