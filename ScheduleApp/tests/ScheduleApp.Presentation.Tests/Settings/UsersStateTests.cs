using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Settings;
using ScheduleApp.Presentation.Tests.Fixtures;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Presentation.Tests.Settings;

/// <summary>Settings → Users (UsersState): another user isn't shown over changes unsaved without asking.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class UsersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task Another_user_picked_over_unsaved_changes_asks_and_each_answer_does_as_it_says() => UiThread.RunAsync(async () =>
    {
        using var services = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await SeedUserAsync("ana");
        await SeedUserAsync("ben");
        var state = new UsersState(UseCase<IUserEditor>(services), new LoggerConfiguration().CreateLogger());
        var answer = UnsavedChangesAnswer.Cancel;
        var asked = new List<string>();
        state.ConfirmUnsavedChanges.RegisterHandler(interaction =>
        {
            asked.Add(interaction.Input);
            interaction.SetOutput(answer);
        });
        await state.LoadCommand.ExecuteAsync();

        await state.PickAsync(User("ana"));
        (state.HasUnsavedChanges, asked.Count).Should().Be((false, 0), "nothing was typed, so nothing is asked");

        state.Rights.Single(r => r.Area == AccessArea.Payroll).CanEdit = true;
        await state.PickAsync(User("ben"));
        (state.Picked!.UserName, state.HasUnsavedChanges, asked.Count).Should().Be(("ana", true, 1));

        answer = UnsavedChangesAnswer.Save;
        await state.PickAsync(User("ben"));
        state.Picked!.UserName.Should().Be("ben");
        User("ana").Rights.Should().ContainSingle().Which.Should().Be(new AreaRight(AccessArea.Payroll, true, true));

        state.FullName = "Ben";
        await state.PickAsync(User("ben"));
        (state.FullName, asked.Count).Should().Be(("Ben", 2), "they're the one shown already, so there's nothing to leave");

        state.FullName = "Benjamin";
        answer = UnsavedChangesAnswer.DontSave;
        await state.NewCommand.ExecuteAsync();
        state.Picked.Should().BeNull();
        User("ben").FullName.Should().NotBe("Benjamin");

        UserDetail User(string name) => state.Users.Single(u => u.UserName == name);
    });
}
