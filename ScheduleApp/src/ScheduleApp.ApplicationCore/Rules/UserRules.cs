using Tinapayan.Shared.Core.Rules;
using ScheduleApp.Domain.Entities;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>A user's name rules, and the one rule that keeps ScheduleApp manageable: an active administrator always remains.</summary>
public static class UserRules
{
    /// <summary>A user name as it's kept: trimmed, required, no longer than its column, with no spaces in it.</summary>
    public static string StoredUserName(string? userName)
    {
        var stored = userName?.Trim() ?? string.Empty;
        if (stored.Length == 0)
        {
            throw new BusinessRuleException("Type a user name.");
        }

        if (stored.Length > User.UserNameMaxLength)
        {
            throw new BusinessRuleException($"A user name can have at most {User.UserNameMaxLength} characters.");
        }

        if (stored.Any(char.IsWhiteSpace))
        {
            throw new BusinessRuleException("A user name can't have spaces in it.");
        }

        return stored;
    }

    /// <summary>A full name as it's kept: trimmed, required, no longer than its column.</summary>
    public static string StoredFullName(string? fullName)
    {
        var stored = fullName?.Trim() ?? string.Empty;
        if (stored.Length == 0)
        {
            throw new BusinessRuleException("Type the person's full name.");
        }

        if (stored.Length > User.FullNameMaxLength)
        {
            throw new BusinessRuleException($"A full name can have at most {User.FullNameMaxLength} characters.");
        }

        return stored;
    }

    /// <summary>
    /// Refuses a change that would leave no active administrator: <paramref name="activeAdministratorsAfter"/> is how many
    /// there would be once it's made.
    /// </summary>
    public static void EnsureAnAdministratorRemains(int activeAdministratorsAfter)
    {
        if (activeAdministratorsAfter < 1)
        {
            throw new BusinessRuleException("ScheduleApp needs at least one active administrator: make someone else one first.");
        }
    }
}
