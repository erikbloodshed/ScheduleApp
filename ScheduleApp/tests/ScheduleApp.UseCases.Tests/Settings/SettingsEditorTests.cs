using AwesomeAssertions;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Settings;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Settings;

/// <summary>ISettingsEditor: read by whom, changed by whom, and never over another PC's save.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SettingsEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Anyone_signed_in_reads_the_policies_and_only_settings_opens_the_clocks_comm_key()
    {
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Schedule)]));
        var editor = UseCase<ISettingsEditor>(clerk);

        (await editor.GetAttendanceAsync(Cancellation)).DefaultWorkTimeHours.Should().Be(10m);
        (await editor.GetPayrollAsync(Cancellation)).StandardHoursPerDay.Should().Be(8m);
        var clock = () => editor.GetPunchClockAsync(Cancellation);
        var saving = () => editor.SaveAttendanceAsync(new(), Cancellation);

        await clock.Should().ThrowAsync<NoRightException>();
        await saving.Should().ThrowAsync<NoRightException>();
    }

    [Test]
    public async Task Settings_saved_on_another_pc_since_are_not_written_over()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<ISettingsEditor>(admin);
        await editor.SavePayrollAsync(new() { CompanyName = "The shop" }, Cancellation);
        var (mine, theirs) = (await editor.GetPayrollAsync(Cancellation), await editor.GetPayrollAsync(Cancellation));
        theirs.OvertimeRatePercentage = 0.30m;
        await editor.SavePayrollAsync(theirs, Cancellation);

        var saving = () => editor.SavePayrollAsync(mine, Cancellation);

        await saving.Should().ThrowAsync<SavedSinceException>();
        var now = await editor.GetPayrollAsync(Cancellation);
        now.OvertimeRatePercentage.Should().Be(0.30m);
        await editor.SavePayrollAsync(now, Cancellation);
    }
}
