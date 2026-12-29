using System.Data.Common;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ScheduleApp.Infrastructure.Queries;

/// <summary>
/// The punches are read through Dapper, as a period has thousands of them; everything else goes through EF Core. A read borrows a DbContext's connection, so it uses the same connection string as EF, and Dapper
/// opens and closes the connection around the query when EF hasn't already opened it. On a context holding a
/// transaction, a read joins that transaction (<see cref="Command"/>), so a save's untracked reads can come
/// through here too.
/// </summary>
internal static class DapperReads
{
    /// <summary>
    /// Maps a snake_case column (<c>punch_type</c>) to its PascalCase property or constructor parameter
    /// (<c>PunchType</c>); an enum kept as its name, as EF keeps them, Dapper parses by itself. Every read goes
    /// through <see cref="Connection"/> or <see cref="Command"/>, so this is set before the first.
    /// </summary>
    static DapperReads()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
    }

    /// <summary>
    /// The ids in <c>@ids</c> (an <see cref="IdList"/>) as a one-column table, for <c>WHERE x IN (…)</c>. Npgsql sends
    /// the array as one parameter however many ids there are, and Dapper leaves it whole for Npgsql rather than
    /// expanding it into a list.
    /// </summary>
    public const string IdsTable = "SELECT unnest(@ids)";

    public static int[] IdList(IEnumerable<int> ids) => [.. ids];

    public static DbConnection Connection(this ScheduleAppDbContext dbContext) => dbContext.Database.GetDbConnection();

    /// <summary>A command on <paramref name="dbContext"/>'s connection, in its transaction if it has one.</summary>
    public static CommandDefinition Command(
        this ScheduleAppDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        new(sql, parameters, dbContext.Database.CurrentTransaction?.GetDbTransaction(), cancellationToken: cancellationToken);

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this ScheduleAppDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        (await dbContext.Connection().QueryAsync<T>(dbContext.Command(sql, parameters, cancellationToken))).AsList();

    public static Task<T?> QuerySingleOrDefaultAsync<T>(
        this ScheduleAppDbContext dbContext, string sql, object? parameters, CancellationToken cancellationToken) =>
        dbContext.Connection().QuerySingleOrDefaultAsync<T?>(dbContext.Command(sql, parameters, cancellationToken));

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(
        this IDbContextFactory<ScheduleAppDbContext> dbContextFactory, string sql, object? parameters, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.QueryAsync<T>(sql, parameters, cancellationToken);
    }

    public static async Task<T?> QuerySingleOrDefaultAsync<T>(
        this IDbContextFactory<ScheduleAppDbContext> dbContextFactory, string sql, object? parameters, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.QuerySingleOrDefaultAsync<T>(sql, parameters, cancellationToken);
    }
}
