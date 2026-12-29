using AwesomeAssertions;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Accounts;

namespace ScheduleApp.Presentation.Tests.App;

/// <summary>What whoever is signed in may see and change, as the screens grey out by it.</summary>
public class CurrentUserStateTests
{
    [Test]
    public void Rights_follow_whoever_is_signed_in()
    {
        var user = new CurrentUserState();
        user.CanView(AccessArea.Payroll).Should().BeFalse("no one is signed in");

        user.Set(new SignedInUser(5, "ben", "Ben", false, [new(AccessArea.Payroll, true, false)]));
        (user.CanView(AccessArea.Payroll), user.CanEdit(AccessArea.Payroll), user.CanView(AccessArea.Schedule)).Should().Be((true, false, false));

        user.Set(new SignedInUser(1, "ana", "Ana", true, []));
        (user.CanEdit(AccessArea.Payroll), user.IsAdministrator).Should().Be((true, true));
    }
}
