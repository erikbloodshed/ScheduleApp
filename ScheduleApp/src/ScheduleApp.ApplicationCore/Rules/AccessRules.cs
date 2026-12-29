using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// What a user may do in each area (docs/adr/0004-each-person-signs-in.md). An administrator may do everything; anyone
/// else what their rights for the area say. Edit brings View. The server checks these in the use cases (EnsureCan…), and
/// the screens ask them only to grey out what can't be done.
/// </summary>
public static class AccessRules
{
    /// <summary>What each area is called on the Users tab and in a refusal.</summary>
    public static string NameOf(AccessArea area) => area switch
    {
        AccessArea.Schedule => "Schedule",
        AccessArea.Employees => "Employees",
        AccessArea.Attendance => "Attendance",
        AccessArea.Payroll => "Payroll",
        AccessArea.PunchClocks => "Punch Clocks",
        AccessArea.Settings => "Settings",
        _ => throw new ArgumentOutOfRangeException(nameof(area), area, null),
    };

    public static bool CanView(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanView: true };

    public static bool CanEdit(User user, AccessArea area) => user.IsAdministrator || RightOf(user, area) is { CanEdit: true };

    public static void EnsureCanView(User user, AccessArea area)
    {
        if (!CanView(user, area))
        {
            throw new NoRightException($"You don't have the right to see {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureCanEdit(User user, AccessArea area)
    {
        if (!CanEdit(user, area))
        {
            throw new NoRightException($"You don't have the right to change {NameOf(area)}. An administrator can give it in Settings → Users.");
        }
    }

    public static void EnsureAdministrator(User user)
    {
        if (!user.IsAdministrator)
        {
            throw new NoRightException("Only an administrator can do that.");
        }
    }

    /// <summary>
    /// <paramref name="rights"/> as they're kept: one row per area at most, Edit bringing View, and an area with no right left
    /// out.
    /// </summary>
    public static List<UserAccessRight> Normalize(IEnumerable<UserAccessRight> rights) =>
        [.. rights
            .GroupBy(right => right.Area)
            .Select(area =>
            {
                var canEdit = area.Any(right => right.CanEdit);
                return new UserAccessRight { Area = area.Key, CanEdit = canEdit, CanView = canEdit || area.Any(right => right.CanView) };
            })
            .Where(right => right.CanView)
            .OrderBy(right => right.Area)];

    private static UserAccessRight? RightOf(User user, AccessArea area) => user.Rights.FirstOrDefault(right => right.Area == area);
}
