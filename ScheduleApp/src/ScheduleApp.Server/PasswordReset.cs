using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;

namespace ScheduleApp.Server;

/// <summary>
/// --reset-password: a user given the password on standard input's first line, made active again, and their sign-ins ended:
/// Reset-Password.ps1, for a forgotten one, on the PC that holds the database.
/// </summary>
internal static class PasswordReset
{
    public static async Task CommandAsync(WebApplication app, string? userName)
    {
        if (userName is null)
        {
            throw new BusinessRuleException("Name the user: --reset-password <user name>.");
        }

        var users = app.Services.GetRequiredService<IUserRepository>();
        var user = await users.FindByUserNameAsync(userName, CancellationToken.None)
            ?? throw new BusinessRuleException($"There's no user named {userName}.");
        (user.PasswordHash, user.PasswordSalt, user.PasswordIterations) = AccountPasswordRules.Hash(Console.ReadLine() ?? string.Empty);
        user.PasswordChangedAt = DateTime.Now;
        user.IsActive = true;
        await users.SaveAsync(user, CancellationToken.None);
        await app.Services.GetRequiredService<ISessionRepository>().EndAllOfAsync(user.Id, DateTime.Now, CancellationToken.None);
        Console.WriteLine($"{user.UserName}'s password is reset, and their sign-ins ended.");
    }
}
