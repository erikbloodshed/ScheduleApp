using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Import;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Infrastructure.Tests.Import;

/// <summary>The one-time import's writing side: into an empty database alone, with the Ids the rows had, and nothing kept that isn't the same.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ImportTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 15);

    private static AppSettings Settings() => new(new() { ClockOutBufferAfter = 7m }, new() { CompanyName = "Tinapayan" }, new() { Address = "10.0.0.2" });

    private static AppData Earlier() => new()
    {
        Departments = [new() { Id = 4, Name = "Packing", SortOrder = 1 }],
        Employees = [new() { Id = 40, Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = 4, DailyRate = 800m, DefaultWorkTimeHours = 8.5m }],
        Holidays = [new() { Id = 3, Date = new(2026, 6, 12), Name = "Independence Day" }],
        ScheduleEntries =
        [
            new() { Id = 90, EmployeeId = 7, Date = Monday, TimeIn = new(8, 0), WorkTimeHours = 8m },
            new() { Id = 91, EmployeeId = 7, Date = Monday.AddDays(1), ScheduleType = ScheduleType.SplitShift, WorkTimeHours = 4m },
        ],
        FlexibleSegments = [new() { Id = 5, ScheduleEntryId = 91, TimeIn = new(8, 0), TimeOut = new(12, 0) }],
        Punches =
        [
            new() { Id = 501, EmployeeId = 7, Timestamp = Monday.ToDateTime(new(8, 0)), PunchType = 0, ImportedAt = Monday.ToDateTime(new(9, 0)) },
            new() { Id = 502, EmployeeId = 7, Timestamp = Monday.ToDateTime(new(16, 0)), PunchType = 1, ImportedAt = Monday.ToDateTime(new(17, 0)) },
        ],
        ManualEntries = [new() { Id = 2, EmployeeId = 7, Timestamp = Monday.AddDays(1).ToDateTime(new(8, 0)), Reason = "Forgot", EnteredBy = "Ana", CreatedAt = Monday.ToDateTime(new(9, 0)) }],
        Pairings = [new() { Id = 6, EmployeeId = 7, Date = Monday, EditedBy = "Ana", EditedAt = Monday.ToDateTime(new(9, 0)) }],
        PairingSlots = [new() { Id = 8, DayPunchPairingId = 6, PunchId = 501, Role = PairingRole.In }],
        PayrollGroups = [new() { Id = 12, Label = "June 1-15, 2026", PeriodStart = new(2026, 6, 1), PeriodEnd = Monday, CreatedAt = Monday.ToDateTime(new(9, 0)), CreatedBy = "Ana" }],
        PayrollGroupEmployees = [new() { Id = 70, PayrollRunId = 12, EmployeeId = 7 }],
        PayrollLines =
        [
            new() { Id = 300, EmployeeId = 7, PeriodStart = new(2026, 6, 1), PeriodEnd = Monday, Type = PayrollAdjustmentType.Incentive, Amount = 50m, Description = "Extra", EnteredBy = "Ana", CreatedAt = Monday.ToDateTime(new(9, 0)) },
        ],
        UndertimeWaivers = [],
    };

    [Test]
    public async Task What_was_read_is_kept_the_same_and_the_next_one_added_gets_a_new_Id()
    {
        var (earlier, settings, told) = (Earlier(), Settings(), new StringWriter());
        User[] users = [new() { UserName = "owner", FullName = "owner", IsAdministrator = true, PasswordHash = [1], PasswordSalt = [2], PasswordIterations = 3 }];

        var isKept = await new NewDatabase(ConnectionString).WriteAsync(earlier, users, settings, kept => ImportCheck.Run(earlier, kept, settings, told));

        isKept.Should().BeTrue(told.ToString());
        told.ToString().Should().Contain("850.00", "a day at 800 and the 50 extra").And.NotContain("DIFFERENT");
        await using var context = CreateDbContext();
        (await context.AttendancePolicies.SingleAsync()).ClockOutBufferAfter.Should().Be(7m);
        (await context.Users.SingleAsync()).UserName.Should().Be("owner");
        var added = new Employee { Pin = 8, LastName = "Reyes", FirstName = "Ana" };
        context.Add(added);
        await context.SaveChangesAsync();
        added.Id.Should().Be(41);
    }

    [Test]
    public async Task Nothing_is_kept_when_what_came_back_isnt_what_was_read()
    {
        var other = Earlier() with { Employees = [new() { Id = 40, Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = 4, DailyRate = 801m, DefaultWorkTimeHours = 8.5m }] };
        var told = new StringWriter();

        var isKept = await new NewDatabase(ConnectionString).WriteAsync(Earlier(), [], Settings(), kept => ImportCheck.Run(other, kept, Settings(), told));

        isKept.Should().BeFalse();
        told.ToString().Should().Contain("DailyRate=801").And.Contain("DailyRate=800");
        await using var context = CreateDbContext();
        (await context.Employees.AnyAsync()).Should().BeFalse();
    }

    [Test]
    public async Task A_database_with_records_is_refused()
    {
        var target = new NewDatabase(ConnectionString);
        await target.EnsureReadyAsync();
        await using var context = CreateDbContext();
        context.Add(new Employee { Pin = 8, LastName = "Reyes", FirstName = "Ana" });
        await context.SaveChangesAsync();

        await target.Invoking(t => t.EnsureReadyAsync()).Should().ThrowAsync<BusinessRuleException>().WithMessage("*has records already*");
    }

    [Test]
    public void The_earlier_apps_settings_are_read_as_the_figures_they_are()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "ConnectionStrings": { "ScheduleDb": "Server=.;Database=Old" },
              "Attendance": { "DeviceIp": "10.0.0.2", "DevicePort": 4371, "DeviceTransport": "Udp", "DefaultWorkTimeHours": 9.5, "Policy": { "ClockInBufferAfter": 3.0, "NightDiffStart": "21:30:00", "CapEarlyClockIn": false } },
              "Payroll": { "CompanyName": "Tinapayan", "Policy": { "OvertimeRatePercentage": 0.3 } }
            }
            """);
        try
        {
            var file = new EarlierSettings(path, path + ".none");
            var (attendance, payroll, clock) = file.Read();

            file.ConnectionString.Should().Be("Server=.;Database=Old");
            (attendance.ClockInBufferAfter, attendance.NightDiffStart, attendance.CapEarlyClockIn, attendance.DefaultWorkTimeHours).Should().Be((3m, new TimeOnly(21, 30), false, 9.5m));
            (payroll.OvertimeRatePercentage, payroll.StandardHoursPerDay, payroll.CompanyName).Should().Be((0.3m, 8m, "Tinapayan"));
            (clock.Address, clock.Port, clock.Transport).Should().Be(("10.0.0.2", 4371, PunchClockTransport.Udp));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void What_was_changed_on_the_earlier_apps_Settings_screen_wins_over_the_file_beside_the_app()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        var shared = path + ".shared";
        File.WriteAllText(path, """
            {
              "ConnectionStrings": { "ScheduleDb": "Server=.;Database=Old" },
              "Attendance": { "DeviceIp": "10.0.0.2", "Policy": { "ClockInBufferAfter": 3.0, "DuplicatePunchMinutes": 7.0 } },
              "Payroll": { "CompanyName": "Tinapayan" }
            }
            """);
        File.WriteAllText(shared, """
            {
              "ConnectionStrings": { "ScheduleDb": "Server=.;Database=Moved" },
              "Attendance": { "DeviceIp": "10.0.0.17", "Policy": { "ClockInBufferAfter": 2 } },
              "Payroll": { "Policy": { "NetPayRoundingMultiple": 1 } }
            }
            """);
        try
        {
            var file = new EarlierSettings(path, shared);
            var (attendance, payroll, clock) = file.Read();

            file.ConnectionString.Should().Be("Server=.;Database=Moved");
            (attendance.ClockInBufferAfter, attendance.DuplicatePunchMinutes).Should().Be((2m, 7m), "what the shared file leaves out is the other's");
            payroll.NetPayRoundingMultiple.Should().Be(1m);
            clock.Address.Should().Be("10.0.0.17");
        }
        finally
        {
            File.Delete(path);
            File.Delete(shared);
        }
    }
}
