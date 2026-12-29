using System.Reflection;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Changes;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.PunchClocks;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;
using ScheduleApp.UseCases.Tests.Fixtures;

namespace ScheduleApp.UseCases.Tests.Changes;

/// <summary>
/// Every save tells the other PCs what it changed (docs/adr/0005), or their screens go on showing what was. Each save there is
/// runs once, in the order the office would do them, and what the database holds is compared before and after it: each kind
/// of record that isn't what it was has to have been announced. A new save fails here until it's added.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class EverySaveAnnouncesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 1);

    /// <summary>What a change to each table is announced as; null for what no screen shows.</summary>
    private static readonly Dictionary<string, ChangeArea?> AreaOf = new()
    {
        ["security_settings"] = ChangeArea.ServerSettings, ["user_sessions"] = ChangeArea.ServerSettings,
        ["users"] = ChangeArea.Users, ["user_access_rights"] = ChangeArea.Users,
        ["employees"] = ChangeArea.Employees, ["departments"] = ChangeArea.Employees,
        ["schedule_entries"] = ChangeArea.Schedule, ["flexible_segments"] = ChangeArea.Schedule, ["holidays"] = ChangeArea.Holidays,
        ["attendance_logs"] = ChangeArea.Punches, ["manual_attendance_logs"] = ChangeArea.Punches,
        ["day_punch_pairings"] = ChangeArea.Punches, ["day_punch_pairing_slots"] = ChangeArea.Punches,
        ["payroll_adjustments"] = ChangeArea.Payroll, ["payroll_undertime_waivers"] = ChangeArea.Payroll,
        ["payroll_runs"] = ChangeArea.PayrollGroups, ["payroll_run_employees"] = ChangeArea.PayrollGroups,
        ["attendance_policies"] = ChangeArea.Settings, ["payroll_policies"] = ChangeArea.Settings, ["punch_clock_settings"] = ChangeArea.Settings,
        ["save_keys"] = null,
    };

    /// <summary>The saves that tell no one, and why.</summary>
    private static readonly Dictionary<(Type, string), string> TellsNoOne = new()
    {
        [(typeof(ISignIn), nameof(ISignIn.CreateFirstAdministratorAsync))] = "no one else can be signed in yet",
        [(typeof(ISignIn), nameof(ISignIn.SignInAsync))] = "every sign-in would load Settings' screens on every PC: Sign-Ins shows it when it's next opened",
        [(typeof(IMyAccount), nameof(IMyAccount.SignOutAsync))] = "as signing in",
    };

    private readonly HashSet<(Type, string)> _done = [];
    private readonly List<string> _unsaid = [];
    private readonly List<ServiceProvider> _services = [];

    [Test]
    public async Task Every_save_tells_of_each_kind_of_record_it_changed()
    {
        var admin = await SeedUserAsync("admin", isAdministrator: true);
        using var services = UseCasesAs(admin, replace: s => s.AddSingleton<IPunchClockReader>(new OnePunchClock()));
        _services.Add(services);

        var (cruz, department) = await StaffAsync();
        await ScheduleAsync();
        await AttendanceAsync();
        await PayrollAsync();
        await SettingsAsync();
        await SavesAsync<IEmployeeEditor>(nameof(IEmployeeEditor.DeleteAsync), e => e.DeleteAsync(cruz, Cancellation));
        await SavesAsync<IEmployeeEditor>(nameof(IEmployeeEditor.DeleteDepartmentAsync), e => e.DeleteDepartmentAsync(department, Cancellation));
        await AccountsAsync(admin);

        string.Join("; ", _unsaid).Should().BeEmpty("another PC's screen would go on showing what was");
        Saves().Except(_done).Except(TellsNoOne.Keys).Select(save => $"{save.Item1.Name}.{save.Item2}").Should().BeEmpty(
            "every save runs here, or says in TellsNoOne why no one is told");
        TellsNoOne.Keys.Except(Saves()).Should().BeEmpty("what's gone needs no reason");
    }

    private async Task<(int Cruz, int Department)> StaffAsync()
    {
        var department = await SavesAsync<IEmployeeEditor, int>(nameof(IEmployeeEditor.SaveDepartmentAsync), e => e.SaveDepartmentAsync(new(0, "Baking"), Cancellation));
        var cruz = await SavesAsync<IEmployeeEditor, int>(nameof(IEmployeeEditor.SaveAsync), e => e.SaveAsync(
            new(new() { Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = department, DailyRate = 600m }, null), Cancellation));
        await SavesAsync<IEmployeeEditor>(nameof(IEmployeeEditor.SetBlacklistedAsync), e => e.SetBlacklistedAsync(cruz, true, Cancellation));
        await SavesAsync<IEmployeeEditor, int>(nameof(IEmployeeEditor.ImportAsync), e => e.ImportAsync(new([new(8, "Diaz", "Eva", "Packing")]), Cancellation));
        return (cruz, department);
    }

    private async Task ScheduleAsync()
    {
        await SavesAsync<IScheduleEditor, int>(nameof(IScheduleEditor.ApplyAsync), e => e.ApplyAsync(
            new([7], [Monday, Monday.AddDays(1)], new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m }), Cancellation));
        await SavesAsync<IScheduleEditor, int>(nameof(IScheduleEditor.ClearAsync), e => e.ClearAsync(new([7], [Monday.AddDays(1)]), Cancellation));
        await SavesAsync<IScheduleEditor, int>(nameof(IScheduleEditor.ImportAsync), e => e.ImportAsync(
            new([new("Night Shift", 9, "Lim", "Bo", [new(Monday, new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m })])]), Cancellation));
        var holiday = await SavesAsync<IHolidayEditor, int>(nameof(IHolidayEditor.SaveAsync), e => e.SaveAsync(new(0, new(2026, 6, 12), "Independence Day", HolidayKind.Regular), Cancellation));
        await SavesAsync<IHolidayEditor>(nameof(IHolidayEditor.DeleteAsync), e => e.DeleteAsync(holiday, Cancellation));
    }

    private async Task AttendanceAsync()
    {
        var eight = Monday.ToDateTime(new(8, 0));
        var manual = await SavesAsync<IPunchEditor, int>(nameof(IPunchEditor.SaveManualAsync), e => e.SaveManualAsync(new(null, 0, 7, eight, 0, null), Cancellation));
        await SavesAsync<IPunchEditor, ImportCount>(nameof(IPunchEditor.ImportManualAsync), e => e.ImportManualAsync(new([new(7, eight.AddHours(9), 1, "", null)]), Cancellation));
        await SavesAsync<IPunchEditor, ImportCount>(nameof(IPunchEditor.ImportFileAsync), e => e.ImportFileAsync(new([new(7, eight.AddHours(8), 1)]), Cancellation));
        await SavesAsync<IPunchEditor>(nameof(IPunchEditor.SavePairingAsync), e => e.SavePairingAsync(new(7, Monday, [new(manual, true, 0, PairingRole.In)]), Cancellation));
        await SavesAsync<IPunchEditor>(nameof(IPunchEditor.ResetPairingAsync), e => e.ResetPairingAsync(7, Monday, Cancellation));
        await SavesAsync<IPunchEditor>(nameof(IPunchEditor.DeleteManualAsync), e => e.DeleteManualAsync(manual, Cancellation));
        await SavesAsync<IPunchClocks, PunchClockFetch>(nameof(IPunchClocks.FetchAsync), e => e.FetchAsync(Cancellation));

        // A command waits in the server's memory, not in a table.
        UseCase<PunchUploads>(Services).Hello("CJIN1");
        await SavesAsync<IPunchClocks>(nameof(IPunchClocks.SendAsync), e => e.SendAsync(new("CJIN1", ClockAction.Check), Cancellation), ChangeArea.PunchClocks);
    }

    private async Task PayrollAsync()
    {
        var (from, to) = (Monday, Monday.AddDays(14));
        var line = await SavesAsync<IPayrollEditor, int>(nameof(IPayrollEditor.SaveLineAsync), e => e.SaveLineAsync(
            new(null, 0, 7, from, to, PayrollAdjustmentType.Charge, 50m, "Uniform"), Cancellation));
        await SavesAsync<IPayrollEditor>(nameof(IPayrollEditor.DeleteLineAsync), e => e.DeleteLineAsync(line, Cancellation));
        await SavesAsync<IPayrollEditor>(nameof(IPayrollEditor.SetUndertimeAsync), e => e.SetUndertimeAsync(new(7, from, to, true), Cancellation));
        var group = await SavesAsync<IPayrollEditor, int>(nameof(IPayrollEditor.CreateGroupAsync), e => e.CreateGroupAsync(new(null, "June A", from, to, [7]), Cancellation));
        await SavesAsync<IPayrollEditor, int>(nameof(IPayrollEditor.AddToGroupAsync), e => e.AddToGroupAsync(group, new([8]), Cancellation));
        await SavesAsync<IPayrollEditor>(nameof(IPayrollEditor.RemoveFromGroupAsync), e => e.RemoveFromGroupAsync(group, 8, Cancellation));
        await SavesAsync<IPayrollEditor>(nameof(IPayrollEditor.DeleteGroupAsync), e => e.DeleteGroupAsync(group, Cancellation));
    }

    private async Task SettingsAsync()
    {
        await SavesAsync<ISettingsEditor>(nameof(ISettingsEditor.SaveAttendanceAsync), e => e.SaveAttendanceAsync(new() { DuplicatePunchMinutes = 3m }, Cancellation));
        await SavesAsync<ISettingsEditor>(nameof(ISettingsEditor.SavePayrollAsync), e => e.SavePayrollAsync(new() { CompanyName = "The shop" }, Cancellation));
        await SavesAsync<ISettingsEditor>(nameof(ISettingsEditor.SavePunchClockAsync), e => e.SavePunchClockAsync(new() { Address = "10.0.0.2" }, Cancellation));
    }

    private async Task AccountsAsync(User admin)
    {
        await SavesAsync<IUserEditor, int>(nameof(IUserEditor.SaveAsync), e => e.SaveAsync(
            new UserSaveRequest(0, "ben", "Ben", false, true, [new AreaRight(AccessArea.Schedule, true, false)], TestPassword, null), Cancellation));
        await SavesAsync<IMyAccount>(nameof(IMyAccount.ChangePasswordAsync), e => e.ChangePasswordAsync(new PasswordChange(TestPassword, TestPassword + "!"), Cancellation));
        await SavesAsync<IMyAccount>(nameof(IMyAccount.ChangePasswordAsync), e => e.ChangePasswordAsync(new PasswordChange(TestPassword + "!", TestPassword), Cancellation));

        await Of<ISignIn>().SignInAsync(new SignInRequest(admin.UserName, TestPassword, "OFFICE"), Cancellation);
        var session = (await Of<IServerSettings>().ListSessionsAsync(Cancellation)).Single().Id;
        await SavesAsync<IServerSettings>(nameof(IServerSettings.EndSessionAsync), e => e.EndSessionAsync(session, Cancellation));
        await SavesAsync<IServerSettings>(nameof(IServerSettings.SaveSecurityAsync), e => e.SaveSecurityAsync(new SecuritySettingsDetail(8, 5), Cancellation));

        // Files, not records.
        await SavesAsync<IServerSettings, string>(nameof(IServerSettings.BackUpNowAsync), e => e.BackUpNowAsync(Cancellation), ChangeArea.ServerSettings);
        await SavesAsync<IServerSettings, BackupStatus>(
            nameof(IServerSettings.SetBackupCopyFolderAsync), e => e.SetBackupCopyFolderAsync(null, Cancellation), ChangeArea.ServerSettings);
    }

    private ServiceProvider Services => _services.Single();

    private T Of<T>()
        where T : notnull => UseCase<T>(Services);

    private Task<bool> SavesAsync<T>(string name, Func<T, Task> save, params ChangeArea[] besides)
        where T : notnull => SavesAsync<T, bool>(name, async useCase =>
        {
            await save(useCase);
            return true;
        }, besides);

    // Runs a save, and notes each kind of record it changed that it didn't tell of.
    private async Task<TAnswer> SavesAsync<T, TAnswer>(string name, Func<T, Task<TAnswer>> save, params ChangeArea[] besides)
        where T : notnull
    {
        _done.Add((typeof(T), name));
        var changes = Services.GetRequiredService<RecordedChanges>();
        var said = changes.Published.Count;
        var tables = await TablesAsync();

        var answer = await save(Of<T>());

        var published = changes.Published.Skip(said).ToList();
        var after = await TablesAsync();
        var changed = after.Where(t => tables[t.Key] != t.Value).Select(t => t.Key).ToList();
        (changed.Count + besides.Length).Should().BePositive($"{typeof(T).Name}.{name} has to change something for this to check it");
        foreach (var table in changed)
        {
            AreaOf.Should().ContainKey(table, "a new table says here what a change to it is announced as");
        }

        _unsaid.AddRange(changed.Select(t => AreaOf[t]).OfType<ChangeArea>().Concat(besides).Distinct()
            .Except(published.Select(p => p.Area)).Select(area => $"{typeof(T).Name}.{name}: {area}"));
        return answer;
    }

    // What each table holds, as one figure: the same only when every row is.
    private async Task<Dictionary<string, string>> TablesAsync()
    {
        await using var db = CreateDbContext();
        var tables = db.Model.GetEntityTypes().Select(t => t.GetSchemaQualifiedTableName()).OfType<string>().Distinct();
        var sql = string.Join(" UNION ALL ", tables.Select(t =>
            $"SELECT '{t.Split('.')[^1]}|' || md5(coalesce(string_agg(r::text, '|' ORDER BY r::text), '')) AS \"Value\" FROM {t} r"));
        return (await db.Database.SqlQueryRaw<string>(sql).ToListAsync(Cancellation)).Select(r => r.Split('|')).ToDictionary(r => r[0], r => r[1]);
    }

    /// <summary>Every save there is: each use case's methods, inherited ones too, but the reads.</summary>
    private static IEnumerable<(Type, string)> Saves() =>
        from useCase in typeof(UseCaseRegistration).Assembly.GetExportedTypes()
        where useCase.IsInterface && !useCase.IsGenericTypeDefinition && !useCase.Name.EndsWith("Queries", StringComparison.Ordinal)
        from method in useCase.GetInterfaces().Append(useCase).SelectMany(i => i.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        where typeof(Task).IsAssignableFrom(method.ReturnType) && !Reads.Any(read => method.Name.StartsWith(read, StringComparison.Ordinal))
        select (useCase, method.Name);

    private static readonly string[] Reads = ["Get", "List"];

    /// <summary>A clock in Settings with one punch no one has yet.</summary>
    private sealed class OnePunchClock : IPunchClockReader
    {
        public Task<PunchClockContents> ReadAsync(PunchClockSettings settings, CancellationToken cancellationToken) =>
            Task.FromResult(new PunchClockContents("MB560", "CJIN1", new([new() { EmployeeId = 8, Timestamp = new(2026, 6, 1, 7, 55, 0) }], 0)));
    }
}
