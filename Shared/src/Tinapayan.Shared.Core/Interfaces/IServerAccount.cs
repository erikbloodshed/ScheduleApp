namespace Tinapayan.Shared.Core.Interfaces;

/// <summary>
/// The app's account on PostgreSQL, this PC's or the one of the shop's that holds the database (the connection string's
/// role), and this Windows user's password for it, kept in the password file Npgsql and PostgreSQL's tools read
/// (pgpass.conf), so no setting holds it. A new PC has neither until it's set up: the sign-in panel does that the first time
/// the app opens, with the password of the server's postgres account, as scripts/Setup-Database.ps1 does. On another PC's
/// server (<see cref="OtherPc"/>) the account is made by setup there, so only its own password is asked for.
/// </summary>
public interface IServerAccount
{
    /// <summary>The app's role on the server.</summary>
    string Role { get; }

    /// <summary>The server, as a message names it: its host and port.</summary>
    string Server { get; }

    /// <summary>The PC the server is on, or null when it's this one.</summary>
    string? OtherPc { get; }

    /// <summary>Whether the app can sign in to the server as <see cref="Role"/>, and if not, whether setting it up would help.</summary>
    Task<ServerAccess> CheckAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Signs in as the server's postgres account with <paramref name="superuserPassword"/> and makes <see cref="Role"/>,
    /// with a new random password kept in this Windows user's password file. A role that's there already is left as it is
    /// (<see cref="AccountSetUp.AlreadyThere"/>): its own password is then asked for (<see cref="KeepPasswordAsync"/>).
    /// A wrong password is a refusal.
    /// </summary>
    Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken);

    /// <summary>
    /// Checks <paramref name="rolePassword"/> by signing in as <see cref="Role"/> with it, then keeps it in this Windows
    /// user's password file: for a role another Windows user of the PC set up. A wrong password is a refusal.
    /// </summary>
    Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken);
}

/// <summary>How the app's sign-in to the server went.</summary>
public enum ServerAccess
{
    /// <summary>The app signs in.</summary>
    Ready,

    /// <summary>Nothing answers where the server should be: PostgreSQL isn't installed, or its service isn't running.</summary>
    NotAnswering,

    /// <summary>
    /// The server answers but won't let the app in: the role isn't there, or this Windows user's password file has no
    /// password for it, or a wrong one. Setting the account up puts it right.
    /// </summary>
    NoAccount,

    /// <summary>
    /// The server is on another PC, which answers but takes no sign-in from this one: setup there hasn't let the shop's
    /// other PCs in, so no password would help.
    /// </summary>
    NotLetIn,
}

/// <summary>What <see cref="IServerAccount.SetUpAsync"/> did.</summary>
public enum AccountSetUp
{
    /// <summary>The role was made, and its password kept for this Windows user.</summary>
    Created,

    /// <summary>The role was there already, so nothing changed: its password is needed.</summary>
    AlreadyThere,
}
