using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Schedules;

/// <summary>IScheduleEditor: scheduling days, a workbook's among them, and the holidays.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ScheduleEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Monday = new(2026, 6, 1);

    private static readonly DayShape EightToFive = new() { ScheduleType = ScheduleType.Normal, TimeIn = new(8, 0), WorkTimeHours = 9m };

    private async Task<ServiceProvider> AdminAsync(params int[] pins)
    {
        var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        foreach (var pin in pins)
        {
            await UseCase<IEmployeeEditor>(admin).SaveAsync(new(new() { Pin = pin, LastName = $"Last{pin}", FirstName = $"First{pin}" }, null), Cancellation);
        }

        return admin;
    }

    [Test]
    public async Task The_same_day_is_given_to_each_employee_on_each_date()
    {
        using var admin = await AdminAsync(7, 8);

        (await UseCase<IScheduleEditor>(admin).ApplyAsync(new([7, 8, 7], [Monday, Monday.AddDays(1)], EightToFive), Cancellation)).Should().Be(4);

        var days = await UseCase<IScheduleQueries>(admin).ListAsync(new(Monday, Monday.AddDays(6)), Cancellation);
        days.Should().HaveCount(4);
        days.Should().OnlyContain(d => d.Shape.TimeIn == new TimeOnly(8, 0) && d.Shape.WorkTimeHours == 9m);
    }

    [Test]
    public async Task A_day_is_kept_with_only_what_its_type_has()
    {
        using var admin = await AdminAsync(7);

        await UseCase<IScheduleEditor>(admin).ApplyAsync(new([7], [Monday], EightToFive with { ScheduleType = ScheduleType.Leave }), Cancellation);

        var leave = (await UseCase<IScheduleQueries>(admin).ListAsync(new(Monday, Monday), Cancellation)).Single().Shape;
        (leave.ScheduleType, leave.TimeIn, leave.IsPaidLeave).Should().Be((ScheduleType.Leave, null, true));
    }

    [Test]
    public async Task Nothing_is_scheduled_when_one_of_them_is_gone_or_nothing_was_selected()
    {
        using var admin = await AdminAsync(7);
        var editor = UseCase<IScheduleEditor>(admin);

        var gone = () => editor.ApplyAsync(new([7, 99], [Monday], EightToFive), Cancellation);
        var noDay = () => editor.ApplyAsync(new([7], [], EightToFive), Cancellation);

        await gone.Should().ThrowAsync<BusinessRuleException>();
        await noDay.Should().ThrowAsync<BusinessRuleException>().WithMessage("Select one or more days first.");
        (await UseCase<IScheduleQueries>(admin).ListAsync(new(Monday, Monday), Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_workbook_adds_its_sheets_and_people_for_who_may_change_employees_too()
    {
        using var admin = await AdminAsync();
        using var scheduler = UseCasesAs(await SeedUserAsync("scheduler", rights: [Right(AccessArea.Schedule, edit: true)]));
        ScheduleImportRequest Book(DayShape shape) => new([new("Baking", 7, "Cruz", "Juan", [new(Monday, shape)]), new("Unassigned", 8, "Diaz", "Eva", [new(Monday, shape)])]);

        var refused = () => UseCase<IScheduleEditor>(scheduler).ImportAsync(Book(EightToFive), Cancellation);
        await refused.Should().ThrowAsync<NoRightException>();
        (await UseCase<IEmployeeQueries>(admin).ListDepartmentsAsync(Cancellation)).Should().BeEmpty();

        (await UseCase<IScheduleEditor>(admin).ImportAsync(Book(EightToFive), Cancellation)).Should().Be(2);
        (await UseCase<IScheduleEditor>(scheduler).ImportAsync(Book(EightToFive with { WorkTimeHours = 10m }), Cancellation)).Should().Be(2, "everyone's here by now");

        var people = await UseCase<IEmployeeQueries>(admin).ListAsync(false, Cancellation);
        people.Single(e => e.Pin == 7).DepartmentId.Should().NotBeNull();
        people.Single(e => e.Pin == 8).DepartmentId.Should().BeNull();
        (await UseCase<IScheduleQueries>(admin).ListAsync(new(Monday, Monday), Cancellation)).Should().OnlyContain(d => d.Shape.WorkTimeHours == 10m);
    }

    [Test]
    public async Task A_workbook_with_someone_on_the_wrong_sheet_or_a_wrong_day_changes_nothing()
    {
        using var admin = await AdminAsync(7);
        var editor = UseCase<IScheduleEditor>(admin);

        var wrongSheet = () => editor.ImportAsync(new([new("Baking", 7, "Last7", "First7", [new(Monday, EightToFive)])]), Cancellation);
        var wrongDay = () => editor.ImportAsync(new([new("Unassigned", 7, "Last7", "First7", [new(Monday, new() { ScheduleType = ScheduleType.Normal })])]), Cancellation);

        await wrongSheet.Should().ThrowAsync<BusinessRuleException>().WithMessage("Employee ID 7 is Last7, First7's, who is in no department, not Baking.");
        await wrongDay.Should().ThrowAsync<BusinessRuleException>().WithMessage("Last7, First7 (7) on Jun 1, 2026: *");
        (await UseCase<IEmployeeQueries>(admin).ListDepartmentsAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task A_date_is_one_holiday()
    {
        using var admin = await AdminAsync();
        var holidays = UseCase<IHolidayEditor>(admin);
        var id = await holidays.SaveAsync(new(0, new(2026, 6, 12), "Independence Day", HolidayKind.Regular), Cancellation);

        var again = () => holidays.SaveAsync(new(0, new(2026, 6, 12), "Another", HolidayKind.Regular), Cancellation);

        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("June 12, 2026 is already listed, as Independence Day.");
        (await holidays.SaveAsync(new(id, new(2026, 6, 13), "Moved", HolidayKind.Special), Cancellation)).Should().Be(id);
        (await holidays.ListAsync(Cancellation)).Should().Equal(new HolidayDetail(id, new(2026, 6, 13), "Moved", HolidayKind.Special));
    }
}
