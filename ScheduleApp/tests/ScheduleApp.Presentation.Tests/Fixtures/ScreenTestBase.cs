using Microsoft.Extensions.DependencyInjection;
using Serilog;
using ScheduleApp.Presentation.App;
using ScheduleApp.Presentation.Attendance;
using ScheduleApp.Presentation.Payroll;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.Tests.Common.Fixtures;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Attendance;
using ScheduleApp.UseCases.Employees;
using ScheduleApp.UseCases.Payroll;
using ScheduleApp.UseCases.Schedules;
using ScheduleApp.UseCases.Settings;

namespace ScheduleApp.Presentation.Tests.Fixtures;

/// <summary>Screens over the use cases in process, on 17 June 2026: Juan (7) and Ana (8), 8:00 to 4:00 on the 16th and 17th, and Juan's punches on both.</summary>
public abstract class ScreenTestBase(DatabaseFixtureBase fixture) : PersistenceTestBase(fixture)
{
    protected static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    protected static readonly DateOnly Today = new(2026, 6, 17);

    protected static readonly TimeProvider Clock = new StandingClock();

    protected static readonly DayShape EightToFour = new() { TimeIn = new(8, 0), WorkTimeHours = 8m };

    /// <summary>The shop, asked as an administrator.</summary>
    protected async Task<ServiceProvider> ShopAsync()
    {
        var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var packing = await SeedDepartmentAsync("Packing");
        foreach (var (pin, last, first, department) in new[] { (7, "Cruz", "Juan", (int?)null), (8, "Reyes", "Ana", packing) })
        {
            await UseCase<IEmployeeEditor>(admin).SaveAsync(new(new() { Pin = pin, LastName = last, FirstName = first, DepartmentId = department, DailyRate = 800m }, null), Cancellation);
        }

        await UseCase<IScheduleEditor>(admin).ApplyAsync(new([7, 8], [Today.AddDays(-1), Today], EightToFour), Cancellation);
        await UseCase<IPunchEditor>(admin).ImportFileAsync(
            new([.. new[] { Today.AddDays(-1), Today }.SelectMany(d => new PunchFileLine[] { new(7, d.ToDateTime(new(8, 0)), 0), new(7, d.ToDateTime(new(16, 0)), 1) })]), Cancellation);
        return admin;
    }

    protected static CurrentUserState SignedIn(params AreaRight[] rights)
    {
        var user = new CurrentUserState();
        user.Set(new SignedInUser(1, "admin", "admin (test)", rights.Length == 0, rights));
        return user;
    }

    protected static ManualEntryState Entry(ServiceProvider services) => new(UseCase<IPunchEditor>(services), UseCase<IEmployeeQueries>(services), Logger);

    protected static PunchDayState PunchDay(ServiceProvider services, ManualEntryState? entry = null) =>
        new(UseCase<IAttendanceQueries>(services), UseCase<IPunchEditor>(services), entry ?? Entry(services), SignedIn(), Logger);

    protected static ScheduleState Schedule(ServiceProvider services, CurrentUserState? user = null) => new(
        new(UseCase<IScheduleQueries>(services), UseCase<IScheduleEditor>(services), UseCase<IHolidayEditor>(services), UseCase<IAttendanceQueries>(services),
            UseCase<ISettingsEditor>(services), UseCase<IEmployeeQueries>(services)),
        Entry(services), PunchDay(services), user ?? SignedIn(), Clock, Logger);

    protected static PayrollState Payroll(ServiceProvider services) => new(
        new(UseCase<IPayrollQueries>(services), UseCase<IPayrollEditor>(services), UseCase<IEmployeeQueries>(services), UseCase<ISettingsEditor>(services)),
        new(UseCase<IPayrollQueries>(services), UseCase<IPayrollEditor>(services), UseCase<IEmployeeQueries>(services), Clock, Logger),
        new(UseCase<IPayrollEditor>(services), UseCase<IEmployeeQueries>(services), Logger), SignedIn(), Clock, Logger);

    private sealed class StandingClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 6, 17, 17, 0, 0), TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 6, 17, 17, 0, 0)));
    }
}
