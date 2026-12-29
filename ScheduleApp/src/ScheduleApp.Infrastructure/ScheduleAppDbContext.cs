using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Postgres;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.Infrastructure;

/// <summary>
/// ScheduleApp's database (docs/adr/0008-postgresql-reached-by-the-server-alone.md), reached by ScheduleApp Server alone: PostgreSQL 19
/// through Npgsql, every table and column snake_case, every text column compared without case, every decimal
/// numeric(18,4) unless its configuration says otherwise, every DateTime local time. Set up in one place,
/// <see cref="Configure(DbContextOptionsBuilder, string)"/>, which the server, the design-time factory and the tests share.
/// </summary>
public sealed class ScheduleAppDbContext(DbContextOptions<ScheduleAppDbContext> options) : DbContext(options)
{
    /// <summary>The ICU collation every text column uses: case-insensitive, so names unique ignoring case stay so.</summary>
    public const string CaseInsensitiveCollation = "case_insensitive";

    /// <summary>The decimal places a stored decimal keeps unless its configuration says otherwise.</summary>
    public const int DecimalScale = 4;

    /// <summary>The clock the stamps read: the server's, or a test's.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;

    public DbSet<User> Users => Set<User>();

    public DbSet<UserAccessRight> UserAccessRights => Set<UserAccessRight>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();

    public DbSet<SaveKey> SaveKeys => Set<SaveKey>();

    public DbSet<Department> Departments => Set<Department>();

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<Holiday> Holidays => Set<Holiday>();

    public DbSet<ScheduleEntry> ScheduleEntries => Set<ScheduleEntry>();

    public DbSet<FlexibleSegment> FlexibleSegments => Set<FlexibleSegment>();

    public DbSet<AttendanceLog> AttendanceLogs => Set<AttendanceLog>();

    public DbSet<ManualAttendanceLog> ManualAttendanceLogs => Set<ManualAttendanceLog>();

    public DbSet<DayPunchPairing> DayPunchPairings => Set<DayPunchPairing>();

    public DbSet<PayrollAdjustment> PayrollAdjustments => Set<PayrollAdjustment>();

    public DbSet<PayrollUndertimeWaiver> PayrollUndertimeWaivers => Set<PayrollUndertimeWaiver>();

    public DbSet<PayrollRun> PayrollRuns => Set<PayrollRun>();

    public DbSet<PayrollRunEmployee> PayrollRunEmployees => Set<PayrollRunEmployee>();

    public DbSet<AttendancePolicy> AttendancePolicies => Set<AttendancePolicy>();

    public DbSet<PayrollPolicy> PayrollPolicies => Set<PayrollPolicy>();

    public DbSet<PunchClockSettings> PunchClockSettings => Set<PunchClockSettings>();

    /// <summary>Now, local time, at the microsecond PostgreSQL keeps, so a stamp read back equals the one written.</summary>
    public DateTime LocalNow() => ToStoredPrecision(Clock.GetLocalNow().DateTime);

    public static DateTime ToStoredPrecision(DateTime time) => time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));

    /// <summary>
    /// The app's section of its database: the PostgreSQL schema its tables are in (DatabaseSections), which every connection
    /// made here names. No entity, migration or query names it.
    /// </summary>
    public const string Section = "schedule";

    /// <summary>The section a connection names: <see cref="Section"/>, but for a restore's, which fills another beside it.</summary>
    private static string SectionOf(string connectionString) => DatabaseSections.Of(connectionString) ?? Section;

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(DatabaseSections.In(connectionString, Section), npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connectionString))).UseSnakeCaseNamingConvention();

    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, DbConnection connection) =>
        options.UseNpgsql(connection, npgsql => npgsql.SetPostgresVersion(19, 0).InSection(SectionOf(connection.ConnectionString))).UseSnakeCaseNamingConvention();

    public static DbContextOptions<ScheduleAppDbContext> CreateOptions(string connectionString) =>
        (DbContextOptions<ScheduleAppDbContext>)Configure(new DbContextOptionsBuilder<ScheduleAppDbContext>(), connectionString).Options;

    public static DbContextOptions<ScheduleAppDbContext> CreateOptions(DbConnection connection) =>
        (DbContextOptions<ScheduleAppDbContext>)Configure(new DbContextOptionsBuilder<ScheduleAppDbContext>(), connection).Options;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasCollation(CaseInsensitiveCollation, locale: "und-u-ks-level2", provider: "icu", deterministic: false);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ScheduleAppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, DecimalScale);
        configurationBuilder.Properties<string>().UseCollation(CaseInsensitiveCollation);
        configurationBuilder.Properties<DateTime>().HaveColumnType("timestamp without time zone");
    }
}
