using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Employees;

/// <summary>IEmployeeEditor and IEmployeeQueries: whose pay is seen by whom, and what makes an employee.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class EmployeeEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static EmployeeSaveRequest New(int pin, string last = "Cruz", string first = "Juan") =>
        new(new() { Pin = pin, LastName = last, FirstName = first, DailyRate = 600m }, null);

    [Test]
    public async Task Anyone_signed_in_picks_from_the_list_and_only_who_may_see_employees_sees_their_pay()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        using var scheduler = UseCasesAs(await SeedUserAsync("scheduler", rights: [Right(AccessArea.Schedule, edit: true)]));
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Employees)]));
        var id = await UseCase<IEmployeeEditor>(admin).SaveAsync(New(7), Cancellation);

        (await UseCase<IEmployeeQueries>(scheduler).ListAsync(false, Cancellation)).Should().ContainSingle().Which.DisplayName.Should().Be("Cruz, Juan");
        var pay = () => UseCase<IEmployeeQueries>(scheduler).GetAsync(id, Cancellation);
        var save = () => UseCase<IEmployeeEditor>(viewer).SaveAsync(New(8), Cancellation);

        await pay.Should().ThrowAsync<NoRightException>();
        await save.Should().ThrowAsync<NoRightException>();
        (await UseCase<IEmployeeQueries>(viewer).GetAsync(id, Cancellation)).DailyRate.Should().Be(600m);
    }

    [Test]
    public async Task An_Employee_ID_is_one_persons_and_stays_theirs()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IEmployeeEditor>(admin);
        var id = await editor.SaveAsync(New(7), Cancellation);
        var opened = await UseCase<IEmployeeQueries>(admin).GetAsync(id, Cancellation);

        var taken = () => editor.SaveAsync(New(7, "Diaz", "Eva"), Cancellation);
        var changed = () => editor.SaveAsync(new(opened with { Pin = 9 }, opened.UpdatedAt), Cancellation);
        var none = () => editor.SaveAsync(New(0), Cancellation);

        await taken.Should().ThrowAsync<BusinessRuleException>();
        await changed.Should().ThrowAsync<BusinessRuleException>().WithMessage(EmployeeEditor.PinStaysText);
        await none.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task A_save_over_another_pcs_is_refused()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IEmployeeEditor>(admin);
        var id = await editor.SaveAsync(New(7), Cancellation);
        var opened = await UseCase<IEmployeeQueries>(admin).GetAsync(id, Cancellation);
        await editor.SaveAsync(new(opened with { DailyRate = 650m }, opened.UpdatedAt), Cancellation);

        var saving = () => editor.SaveAsync(new(opened with { DailyRate = 700m }, opened.UpdatedAt), Cancellation);

        await saving.Should().ThrowAsync<SavedSinceException>();
        (await UseCase<IEmployeeQueries>(admin).GetAsync(id, Cancellation)).DailyRate.Should().Be(650m);
    }

    [Test]
    public async Task A_workbook_adds_who_is_new_and_leaves_what_it_has_blank()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IEmployeeEditor>(admin);
        var id = await editor.SaveAsync(New(7), Cancellation);

        (await editor.ImportAsync(new([new(7, "Cruz", "Juana", "Baking", Sss: 100m), new(8, "Diaz", "Eva", "baking", DailyRate: 500m)]), Cancellation)).Should().Be(2);

        var cruz = await UseCase<IEmployeeQueries>(admin).GetAsync(id, Cancellation);
        (cruz.FirstName, cruz.DailyRate, cruz.DefaultSss).Should().Be(("Juana", 600m, 100m));
        (await UseCase<IEmployeeQueries>(admin).ListDepartmentsAsync(Cancellation)).Should().ContainSingle("a department's name is one whatever its capitals");
    }

    [Test]
    public async Task A_workbook_with_a_wrong_row_changes_nothing()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IEmployeeEditor>(admin);

        var wrong = () => editor.ImportAsync(new([new(7, "Cruz", "Juan", "Baking"), new(8, "Diaz", "Eva", DailyRate: -1m)]), Cancellation);
        var twice = () => editor.ImportAsync(new([new(7, "Cruz", "Juan"), new(7, "Diaz", "Eva")]), Cancellation);

        await wrong.Should().ThrowAsync<BusinessRuleException>();
        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage("Employee ID 7 is there twice.");
        (await UseCase<IEmployeeQueries>(admin).ListAsync(true, Cancellation)).Should().BeEmpty();
        (await UseCase<IEmployeeQueries>(admin).ListDepartmentsAsync(Cancellation)).Should().BeEmpty();
    }
}
