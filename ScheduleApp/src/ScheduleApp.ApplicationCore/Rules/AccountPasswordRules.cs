using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.ApplicationCore.Rules;

/// <summary>
/// A user's password on ScheduleApp Server, which is asked for over the network, so it's longer than the shop's other apps ask
/// (<see cref="PasswordRules"/>). Every password made here is hashed through this, never <see cref="PasswordRules.Hash"/>.
/// </summary>
public static class AccountPasswordRules
{
    public const int MinLength = 8;

    /// <summary>A new salt and the hash of <paramref name="password"/> with it; refuses one too short or too long.</summary>
    public static (byte[] Hash, byte[] Salt, int Iterations) Hash(string password) => PasswordRules.Hash(password, MinLength);
}
