using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Saving;
using ScheduleApp.UseCases.Tests.Fixtures;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Tests.Saving;

/// <summary>A new record's save sent again as its answer was lost (docs/adr/0021): the record is made once.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SaveOnceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly From = new(2026, 6, 1);
    private static readonly DateOnly To = new(2026, 6, 15);

    [Test]
    [Arguments("a manual entry")]
    [Arguments("a payroll line")]
    [Arguments("a payroll group")]
    public async Task Sent_twice_it_is_made_once(string what)
    {
        using var admin = await AdminAsync();
        var key = Guid.NewGuid();

        var first = await SendAsync(admin, what, key, 10);
        var again = await SendAsync(admin, what, key, 10);
        var changed = () => SendAsync(admin, what, key, 9);

        again.Should().Be(first);
        await changed.Should().ThrowAsync<SavedSinceException>().WithMessage(SaveOnce.ChangedSinceText);
        (await RecordsAsync()).Should().Be(1);
        (await SendAsync(admin, what, Guid.NewGuid(), 11)).Should().NotBe(first, "another form's is another record");
    }

    [Test]
    public async Task One_deleted_since_is_made_anew()
    {
        using var admin = await AdminAsync();
        var key = Guid.NewGuid();
        var first = await SendAsync(admin, "a payroll line", key, 10);
        await UseCase<IPayrollEditor>(admin).DeleteLineAsync(first, Cancellation);

        var anew = await SendAsync(admin, "a payroll line", key, 20);

        anew.Should().NotBe(first);
        (await SendAsync(admin, "a payroll line", key, 20)).Should().Be(anew);
    }

    [Test]
    public async Task Sent_again_while_the_first_is_still_being_saved_it_waits_and_is_told_the_same()
    {
        using var admin = await AdminAsync();
        var key = Guid.NewGuid();

        var made = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => SendAsync(admin, "a payroll line", key, 10))));

        made.Distinct().Should().ContainSingle();
        (await RecordsAsync()).Should().Be(1);
    }

    [Test]
    public async Task A_key_is_let_go_of_after_its_days_as_another_is_kept()
    {
        using var admin = await AdminAsync();
        await SendAsync(admin, "a payroll line", Guid.NewGuid(), 1);
        var (recent, last) = (Guid.NewGuid(), Guid.NewGuid());
        await SendAsync(admin, "a payroll line", recent, 2);
        await using (var db = CreateDbContext())
        {
            await db.SaveKeys.Where(k => k.Key != recent).ExecuteUpdateAsync(
                set => set.SetProperty(k => k.SavedAt, k => k.SavedAt.AddDays(-SaveKey.KeptDays - 1)), Cancellation);
        }

        await SendAsync(admin, "a payroll line", last, 3);

        await using var after = CreateDbContext();
        (await after.SaveKeys.Select(k => k.Key).ToListAsync(Cancellation)).Should().BeEquivalentTo([recent, last]);
    }

    private static Task<int> SendAsync(ServiceProvider admin, string what, Guid key, int number) => what switch
    {
        "a manual entry" => UseCase<IPunchEditor>(admin).SaveManualAsync(new(key, 0, 7, From.ToDateTime(new(8, number)), 0, "Forgot"), Cancellation),
        "a payroll line" => UseCase<IPayrollEditor>(admin).SaveLineAsync(new(key, 0, 7, From, To, PayrollAdjustmentType.Charge, number, "Uniform"), Cancellation),
        _ => UseCase<IPayrollEditor>(admin).CreateGroupAsync(new(key, $"Group {number}", From, To, [7]), Cancellation),
    };

    private async Task<int> RecordsAsync()
    {
        await using var db = CreateDbContext();
        return await db.ManualAttendanceLogs.CountAsync(Cancellation) + await db.PayrollAdjustments.CountAsync(Cancellation) + await db.PayrollRuns.CountAsync(Cancellation);
    }

    private async Task<ServiceProvider> AdminAsync()
    {
        var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IEmployeeEditor>(admin).SaveAsync(new(new() { Pin = 7, LastName = "Cruz", FirstName = "Juan" }, null), Cancellation);
        return admin;
    }
}
