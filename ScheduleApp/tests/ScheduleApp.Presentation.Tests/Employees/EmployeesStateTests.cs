using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Presentation.Employees;
using ScheduleApp.Presentation.Tests.Fixtures;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;

namespace ScheduleApp.Presentation.Tests.Employees;

/// <summary>The Employees screen: one form beside the list, which asks before it leaves what's typed.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class EmployeesStateTests(DatabaseFixture fixture) : ScreenTestBase(fixture)
{
    private static EmployeesState Employees(ServiceProvider services) => new(UseCase<IEmployeeQueries>(services), UseCase<IEmployeeEditor>(services), Logger);

    [Test]
    public Task A_new_one_saved_is_listed_and_one_changed_keeps_the_rest() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        var state = Employees(services);
        await state.LoadCommand.ExecuteAsync();
        await state.NewCommand.ExecuteAsync();

        state.Form = state.Form with { Pin = 9, LastName = "Santos", FirstName = "Jose", DailyRate = 645m };
        await state.SaveCommand.ExecuteAsync();

        (state.ErrorMessage, state.HasUnsavedChanges, state.FormTitle).Should().Be((null, false, "Santos, Jose"));
        state.Listed.Select(e => e.Pin).Should().Equal(7, 8, 9);

        state.Form = state.Form with { FirstName = "Joseph" };
        await state.SaveCommand.ExecuteAsync();
        (state.Form.DailyRate, state.Listed[^1].DisplayName).Should().Be((645m, "Santos, Joseph"));
    });

    [Test]
    public Task Another_picked_over_changes_asks_and_Cancel_stays() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        var state = Employees(services);
        await state.LoadCommand.ExecuteAsync();
        var (juan, ana) = (state.Employees.Single(e => e.Pin == 7), state.Employees.Single(e => e.Pin == 8));
        await state.PickAsync(juan);
        state.Form = state.Form with { FirstName = "Juanito" };
        var answer = UnsavedChangesAnswer.Cancel;
        state.ConfirmUnsavedChanges.RegisterHandler(i => i.SetOutput(answer));

        await state.PickAsync(ana);
        state.Form.FirstName.Should().Be("Juanito");

        answer = UnsavedChangesAnswer.Save;
        await state.PickAsync(ana);
        state.Form.FirstName.Should().Be("Ana");
        state.Employees.Single(e => e.Pin == 7).FirstName.Should().Be("Juanito");
    });

    [Test]
    public Task One_blacklisted_leaves_the_list_until_its_asked_for() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        var state = Employees(services);
        state.ConfirmDelete.RegisterHandler(i => i.SetOutput(true));
        await state.LoadCommand.ExecuteAsync();
        await state.PickAsync(state.Employees.Single(e => e.Pin == 8));

        await state.BlacklistCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Listed.Select(e => e.Pin).Should().Equal(7);
        state.ShowLeft = true;
        state.Listed.Select(e => e.Pin).Should().Equal(7, 8);
    });
}
