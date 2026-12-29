using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Infrastructure.Repositories;
using ScheduleApp.Infrastructure.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;

namespace ScheduleApp.Infrastructure.Tests.Persistence;

/// <summary>The employees, departments, holidays and scheduled days, as they're kept.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StaffPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 1);

    private EmployeeRepository Employees => new(CreateDbContextFactory());

    private DepartmentRepository Departments => new(CreateDbContextFactory());

    private ScheduleRepository Schedule => new(CreateDbContextFactory());

    [Test]
    public async Task An_employee_read_with_their_department_is_saved_again_into_another()
    {
        var baking = await Departments.SaveAsync(new Department { Name = "Baking" }, Cancellation);
        var packing = await Departments.SaveAsync(new Department { Name = "Packing" }, Cancellation);
        var id = await Employees.SaveAsync(new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = baking, DailyRate = 645.5m }, Cancellation);

        var read = (await Employees.FindAsync(id, Cancellation))!;
        read.Department!.Name.Should().Be("Baking");
        read.DepartmentId = packing;
        await Employees.SaveAsync(read, Cancellation);

        var again = (await Employees.FindByPinAsync(7, Cancellation))!;
        (again.Id, again.Department!.Name, again.DailyRate).Should().Be((id, "Packing", 645.5m));
        (await Departments.ListAsync(Cancellation)).Select(d => d.Name).Should().Equal("Baking", "Packing");
    }

    [Test]
    public async Task Deleting_an_employee_takes_their_schedule_and_leaves_their_punches_and_payroll_lines()
    {
        var id = await Employees.SaveAsync(new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan" }, Cancellation);
        await Schedule.ReplaceAsync([new() { EmployeeId = 7, Date = Monday, ScheduleType = ScheduleType.RestDay }], Cancellation);
        await new PunchRepository(CreateDbContextFactory()).AddNewAsync([new() { EmployeeId = 7, Timestamp = new(2026, 6, 1, 8, 0, 0) }], Cancellation);
        await new PayrollRepository(CreateDbContextFactory()).SaveAdjustmentAsync(
            new() { EmployeeId = 7, PeriodStart = Monday, PeriodEnd = Monday, Type = PayrollAdjustmentType.SSS, Amount = 1m, Description = "SSS", EnteredBy = "x" }, Cancellation);

        await Employees.DeleteAsync(id, Cancellation);

        await using var db = CreateDbContext();
        (await db.ScheduleEntries.CountAsync(Cancellation), await db.AttendanceLogs.CountAsync(Cancellation), await db.PayrollAdjustments.CountAsync(Cancellation))
            .Should().Be((0, 1, 1));
    }

    [Test]
    public async Task Deleting_a_department_leaves_its_employees_in_none()
    {
        var baking = await Departments.SaveAsync(new Department { Name = "Baking" }, Cancellation);
        var id = await Employees.SaveAsync(new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan", DepartmentId = baking }, Cancellation);

        await Departments.DeleteAsync(baking, Cancellation);

        (await Employees.FindAsync(id, Cancellation))!.DepartmentId.Should().BeNull();
    }

    [Test]
    public async Task Those_who_left_are_listed_only_when_asked_for()
    {
        await Employees.SaveAsync(new Employee { Pin = 1, LastName = "Zeta", FirstName = "Ana" }, Cancellation);
        await Employees.SaveAsync(new Employee { Pin = 2, LastName = "Abad", FirstName = "Ben", IsBlacklisted = true }, Cancellation);

        (await Employees.ListAsync(withBlacklisted: false, Cancellation)).Select(e => e.Pin).Should().Equal(1);
        (await Employees.ListAsync(withBlacklisted: true, Cancellation)).Select(e => e.Pin).Should().Equal(2, 1);
        (await Employees.ListByPinsAsync([1, 2, 3], Cancellation)).Should().HaveCount(2, "one who left still has their past days, and 3 is nobody's");
    }

    [Test]
    public async Task A_day_scheduled_again_takes_the_place_of_what_was_there_windows_and_all()
    {
        await Employees.SaveAsync(new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan" }, Cancellation);
        await Employees.SaveAsync(new Employee { Pin = 8, LastName = "Diaz", FirstName = "Eva" }, Cancellation);
        ScheduleEntry Split(int pin) => new()
        {
            EmployeeId = pin, Date = Monday, ScheduleType = ScheduleType.SplitShift, WorkTimeHours = 8m,
            FlexibleSegments = [new() { TimeIn = new(13, 0), TimeOut = new(17, 0) }, new() { TimeIn = new(4, 0), TimeOut = new(8, 0), ClockInBufferHours = 0.5m }],
        };
        await Schedule.ReplaceAsync([Split(7), Split(8)], Cancellation);

        await Schedule.ReplaceAsync([new() { EmployeeId = 7, Date = Monday, ScheduleType = ScheduleType.Normal, TimeIn = new(8, 0), WorkTimeHours = 8m }], Cancellation);

        var kept = await Schedule.ListAsync(Monday, Monday, null, Cancellation);
        kept.Should().HaveCount(2);
        var cruz = kept.Single(e => e.EmployeeId == 7);
        (cruz.ScheduleType, cruz.FlexibleSegments.Count, cruz.Employee!.LastName).Should().Be((ScheduleType.Normal, 0, "Cruz"));
        kept.Single(e => e.EmployeeId == 8).FlexibleSegments.Should().HaveCount(2);
        await using var db = CreateDbContext();
        (await db.Set<FlexibleSegment>().CountAsync(Cancellation)).Should().Be(2, "the replaced day's windows went with it");
    }

    [Test]
    public async Task Clearing_takes_only_those_employees_on_those_dates()
    {
        await Employees.SaveAsync(new Employee { Pin = 7, LastName = "Cruz", FirstName = "Juan" }, Cancellation);
        await Employees.SaveAsync(new Employee { Pin = 8, LastName = "Diaz", FirstName = "Eva" }, Cancellation);
        await Schedule.ReplaceAsync(
            [.. Enumerable.Range(7, 2).SelectMany(pin => Enumerable.Range(0, 3).Select(i => new ScheduleEntry { EmployeeId = pin, Date = Monday.AddDays(i), ScheduleType = ScheduleType.RestDay }))],
            Cancellation);

        var cleared = await Schedule.ClearAsync([7], [Monday, Monday.AddDays(2), Monday.AddDays(9)], Cancellation);

        cleared.Should().Be(2);
        (await Schedule.ListAsync(Monday, Monday.AddDays(9), [7], Cancellation)).Select(e => e.Date).Should().Equal(Monday.AddDays(1));
        (await Schedule.ListAsync(Monday, Monday.AddDays(9), [8], Cancellation)).Should().HaveCount(3);
    }

    [Test]
    public async Task The_holidays_among_some_days_are_told_by_date()
    {
        var holidays = new HolidayRepository(CreateDbContextFactory());
        var id = await holidays.SaveAsync(new Holiday { Date = new(2026, 6, 12), Name = "Independence Day" }, Cancellation);
        await holidays.SaveAsync(new Holiday { Date = new(2026, 12, 25), Name = "Christmas" }, Cancellation);

        await holidays.SaveAsync(new Holiday { Date = new(2026, 8, 21), Name = "Ninoy Aquino Day", Kind = HolidayKind.Special }, Cancellation);

        (await holidays.ListAsync(new(2026, 6, 12), new(2026, 8, 21), Cancellation)).Select(h => (h.Date, h.Kind)).Should()
            .Equal((new DateOnly(2026, 6, 12), HolidayKind.Regular), (new DateOnly(2026, 8, 21), HolidayKind.Special));
        (await holidays.FindByDateAsync(new(2026, 6, 12), Cancellation))!.Id.Should().Be(id);
        await holidays.DeleteAsync(id, Cancellation);
        (await holidays.SaveAsync(new Holiday { Id = id, Date = new(2026, 6, 12), Name = "Back" }, Cancellation)).Should().Be(0, "it's gone");
    }
}
