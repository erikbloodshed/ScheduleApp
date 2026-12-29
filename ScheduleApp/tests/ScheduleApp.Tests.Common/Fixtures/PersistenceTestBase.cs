using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Infrastructure;
using ScheduleApp.Infrastructure.Services;
using ScheduleApp.UseCases;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Tests.Common.Fixtures;

/// <summary>
/// A test on the project's own database (tests/CLAUDE.md): reset before each test, with ways to reach it the app's own way.
/// Each concrete class carries [NotInParallel(DatabaseCollection.Name)] and a keyed [ClassDataSource&lt;DatabaseFixture&gt;].
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    /// <summary>The password every test user is given.</summary>
    public const string TestPassword = "correct horse";

    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    protected string ConnectionString => fixture.ConnectionString;

    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected ScheduleAppDbContext CreateDbContext() => new(ScheduleAppDbContext.CreateOptions(fixture.ConnectionString));

    protected IDbContextFactory<ScheduleAppDbContext> CreateDbContextFactory(TimeProvider? clock = null) =>
        new SharedTransactionDbContextFactory(fixture.ConnectionString, clock);

    protected IUnitOfWork CreateUnitOfWork() => new SharedTransactionDbContextFactory(fixture.ConnectionString);

    /// <summary>A user saved straight to the database, with <see cref="TestPassword"/> and the rights given.</summary>
    protected async Task<User> SeedUserAsync(string userName, bool isAdministrator = false, bool isActive = true, params UserAccessRight[] rights)
    {
        var (hash, salt, iterations) = AccountPasswordRules.Hash(TestPassword);
        var user = new User
        {
            UserName = userName,
            FullName = $"{userName} (test)",
            PasswordHash = hash,
            PasswordSalt = salt,
            PasswordIterations = iterations,
            IsAdministrator = isAdministrator,
            IsActive = isActive,
            Rights = AccessRules.Normalize(rights),
        };
        await using var dbContext = CreateDbContext();
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync(Cancellation);
        return user;
    }

    /// <summary>A department saved straight to the database; its id.</summary>
    protected async Task<int> SeedDepartmentAsync(string name)
    {
        var department = new Department { Name = name };
        await using var dbContext = CreateDbContext();
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync(Cancellation);
        return department.Id;
    }

    protected static UserAccessRight Right(AccessArea area, bool view = true, bool edit = false) =>
        new() { Area = area, CanView = view, CanEdit = edit };

    /// <summary>
    /// The use cases run in process, as ScheduleApp Server runs them, as <paramref name="user"/> (none: no one is signed in), with
    /// the changes they publish recorded. <paramref name="replace"/> swaps what stands outside the server, such as a punch clock.
    /// </summary>
    protected ServiceProvider UseCasesAs(User? user, TimeProvider? clock = null, Action<IServiceCollection>? replace = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = fixture.ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddScheduleAppDatabase(configuration, clock);
        services.AddScheduleAppUseCases();
        if (clock is not null)
        {
            services.AddSingleton(clock);
        }

        services.AddSingleton<IServerBackups>(new NoBackups());
        services.AddSingleton(new AutomaticBackups(new NoBackups(), new JsonViewStateStore(Path.Combine(Path.GetTempPath(), $"scheduleapp-{Guid.NewGuid():N}.json")), new NoBackups(), new AutomaticBackupWords("Settings → Backups")));
        services.AddSingleton(new BackupSchedule(IsDaily: true));
        services.AddSingleton<ICurrentUser>(new TestCurrentUser(user));
        services.AddSingleton<RecordedChanges>();
        services.AddSingleton<IChangeFeed>(provider => provider.GetRequiredService<RecordedChanges>());
        replace?.Invoke(services);
        return services.BuildServiceProvider();
    }

    /// <summary>A use case of <paramref name="provider"/>, in a scope of its own, as a request is.</summary>
    protected static T UseCase<T>(ServiceProvider provider)
        where T : notnull => provider.CreateScope().ServiceProvider.GetRequiredService<T>();

    private sealed class TestCurrentUser(User? user) : ICurrentUser
    {
        public User User => user ?? throw new NotSignedInException();

        public long SessionId => 0;
    }

    private sealed class NoBackups : IServerBackups, IDailyBackups, IBackupsLog
    {
        public string Folder => Path.GetTempPath();

        public Task<string> BackUpAsync(BackupKind kind, CancellationToken cancellationToken) => Task.FromResult(Path.Combine(Folder, kind + ".backup"));

        public IReadOnlyList<BackupFile> List() => [];

        public DatabaseBackup? NewestAutomatic() => null;

        public void EnsureCanCopyTo(string folder)
        {
        }

        public Task<DatabaseBackup?> NewestAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task<DatabaseBackup?> NewestTakenAsync(CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task<DatabaseBackup?> BackUpDailyIfDueAsync(DateTime now, CancellationToken cancellationToken) => Task.FromResult<DatabaseBackup?>(null);

        public Task AnalyzeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CopyToAsync(DatabaseBackup backup, string destinationPath, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<BackupProof> ProveAsync(DatabaseBackup backup, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Information(string message)
        {
        }

        public void Warning(string message, Exception? exception = null)
        {
        }
    }
}
