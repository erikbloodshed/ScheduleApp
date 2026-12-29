using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.ApplicationCore.Payroll;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Payroll;
using ScheduleApp.Presentation.Tests.Fixtures;
using Tinapayan.Shared.Testing.Screens;

namespace ScheduleApp.Presentation.Tests.Payroll;

/// <summary>The Payroll screen: a payroll made in its three steps, then its payslips, each line saved as it's typed.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PayrollStateTests(DatabaseFixture fixture) : ScreenTestBase(fixture)
{
    private static async Task<PayrollState> MadeAsync(ServiceProvider services)
    {
        var state = Payroll(services);
        await state.LoadCommand.ExecuteAsync();
        await state.NewCommand.ExecuteAsync();
        await state.Run.NextCommand.ExecuteAsync();
        await state.Run.NextCommand.ExecuteAsync();
        await state.Run.SaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.Results.Count == 2, () => $"{state.ErrorMessage} {state.Run.ErrorMessage}");
        return state;
    }

    [Test]
    public Task A_new_payroll_starts_on_todays_half_month_with_everyone_and_shows_once_its_saved() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = Payroll(services);
        await state.LoadCommand.ExecuteAsync();

        await state.NewCommand.ExecuteAsync();
        (state.Run.IsOpen, state.Run.Label, state.Run.Staff.Ticked.Count).Should().Be((true, "June 16-30, 2026", 2));
        await state.Run.NextCommand.ExecuteAsync();
        await state.Run.NextCommand.ExecuteAsync();
        state.Run.Results.Select(r => (r.EmployeeName, r.NetPay)).Should().Equal(("Cruz, Juan", 1600m), ("Reyes, Ana", 0m));
        await state.Run.SaveCommand.ExecuteAsync();

        await Settle.UntilAsync(state, () => state.Results.Count == 2);
        (state.Run.IsOpen, state.Group!.Label).Should().Be((false, "June 16-30, 2026"));
    });

    [Test]
    public Task What_a_payslips_boxes_are_given_is_saved_and_paid() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = await MadeAsync(services);
        await Settle.PickAsync(state, () => state.Pick(state.Results[0]), () => state.Slip is not null);

        await state.SetAmountAsync(LineOf(state, PayrollAdjustmentType.CashAdvance), 300m);
        await state.SaveLineAsync(PayrollAdjustmentType.Incentive, null, "Perfect attendance", 500m);

        await Settle.UntilAsync(state, () => state.Slip!.Result.NetPay == 1800m, () => $"{state.Slip!.Result.NetPay} {state.ErrorMessage}");
        state.Results[0].NetPay.Should().Be(1800m, "the list has it too");

        state.ConfirmDelete.RegisterHandler(i => i.SetOutput(true));
        await state.DeleteLineAsync(LineOf(state, PayrollAdjustmentType.Incentive).Adjustments.Single());
        await Settle.UntilAsync(state, () => state.Slip!.Result.NetPay == 1300m);
    });

    [Test]
    public Task One_taken_out_can_be_added_again() => UiThread.RunAsync(async () =>
    {
        using var services = await ShopAsync();
        using var state = await MadeAsync(services);
        state.ConfirmDelete.RegisterHandler(i => i.SetOutput(true));

        await state.RemoveAsync(state.Results[1]);
        await Settle.UntilAsync(state, () => state.Results.Count == 1);

        await state.AddStaffCommand.ExecuteAsync();
        state.Newcomers.Staff.Employees.Select(e => e.Pin).Should().Equal(8);
        state.Newcomers.Staff.TickPins([8]);
        await state.Newcomers.SaveCommand.ExecuteAsync();
        await Settle.UntilAsync(state, () => state.Results.Count == 2, () => $"{state.ErrorMessage}");
    });

    private static PayrollAdjustmentGroup LineOf(PayrollState state, PayrollAdjustmentType type) =>
        state.Slip!.Result.GrossPayAdjustmentGroups.Concat(state.Slip.Result.DeductionAdjustmentGroups).Single(g => g.Type == type);
}
