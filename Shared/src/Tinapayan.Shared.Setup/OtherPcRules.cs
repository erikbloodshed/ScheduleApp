using System.Net;

namespace Tinapayan.Shared.Setup;

/// <summary>Where the shop's database is, for an app being installed (the repository's docs/adr/0005).</summary>
public enum DatabasePlace
{
    /// <summary>On this PC, which alone opens it.</summary>
    ThisPc,

    /// <summary>On this PC, and the shop's other PCs open it over the shop's network.</summary>
    ThisPcForOthers,

    /// <summary>On another of the shop's PCs, where the app's setup was run first.</summary>
    OtherPc,
}

/// <summary>
/// The app on a PC that opens the database of another (the repository's docs/adr/0005): the other PC's name as it's typed,
/// and what PostgreSQL there says of the app's role signing in, in words that say what to do about it.
/// </summary>
public static class OtherPcRules
{
    /// <summary>What libpq, and so psql, is told of a connection to another PC: encrypted, with a server that knows the role's password.</summary>
    public static IReadOnlyDictionary<string, string> Secured { get; } = new Dictionary<string, string>
    {
        ["PGSSLMODE"] = "require",
        ["PGCHANNELBINDING"] = "require",
    };

    /// <summary>A PC's name as it's taken: trimmed, in lower case, as Windows takes a name in any case and pgpass.conf only as it's written.</summary>
    public static string Clean(string typed) => typed.Trim().ToLowerInvariant();

    /// <summary>Whether <paramref name="server"/> is this PC by any of its names and addresses (<paramref name="thisPc"/>), or none at all.</summary>
    public static bool IsThisPc(string? server, params IEnumerable<string> thisPc) =>
        server is null || Clean(server) is "" or "localhost" or "."
        || (AddressOf(server) is { } address ? IPAddress.IsLoopback(address) || thisPc.Any(name => address.Equals(AddressOf(name)))
            : thisPc.Any(name => Clean(name) == Clean(server)));

    // An address as it's compared: without the network adapter IPv6 writes after one of a single network's (fe80::1%5).
    private static IPAddress? AddressOf(string name) => IPAddress.TryParse(Clean(name), out var address) ? new IPAddress(address.GetAddressBytes()) : null;

    /// <summary>Why a typed name (<see cref="Clean"/>) can't be another PC's, or null when it can.</summary>
    public static string? Problem(string server, params IEnumerable<string> thisPc) =>
        server.Length == 0 ? "Type the PC's name, as Windows has it there (Settings > System > About), or its address."
        : IsThisPc(server, thisPc) ? "That's this PC."
        : IPAddress.TryParse(server, out _) ? null
        : server.Length > 253 || !server.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_')
            ? "A PC's name is letters, digits and - only."
        : null;

    /// <summary>
    /// Why the role couldn't be signed in to <paramref name="database"/> on <paramref name="server"/>, from what psql said
    /// in English: what each is put right by is on that PC, unless it's the password.
    /// </summary>
    public static PostgresCheckResult Refusal(string errors, AppDescription app, string server, string database)
    {
        bool Says(string words) => errors.Contains(words, StringComparison.OrdinalIgnoreCase);
        var letIn = $"On {server}, run {app.Name}'s setup and choose to let the shop's other PCs use its database.";
        return Says("password authentication failed") || Says("channel binding")
                ? new PostgresCheckResult($"PostgreSQL on {server} refused that password. It's {app.Name}'s own, which its setup shows on {server}.", Refused: true)
            : Says("could not translate host name") ? new PostgresCheckResult($"No PC called {server} answers on this network. Check its name and that it's on, or type its address.")
            : Says("pg_hba.conf") || Says("does not support SSL") ? new PostgresCheckResult($"PostgreSQL on {server} doesn't let {app.Name} in from other PCs. {letIn}")
            : Says($"database \"{database}\" does not exist")
                ? new PostgresCheckResult($"There's no database {database} on {server}. Install {app.Name} there first, or update it there.")
            : Says("Connection refused") || Says("timeout") || Says("timed out") ? new PostgresCheckResult($"PostgreSQL didn't answer on {server}. Check the PC is on. {letIn}")
            : new PostgresCheckResult($"{app.Name} couldn't sign in to PostgreSQL on {server}: {errors.Trim()}");
    }

    /// <summary>What's said where the role got in, and the database holds nothing of the app's.</summary>
    public static PostgresCheckResult NoSection(AppDescription app, string server, string database) =>
        new($"The database {database} on {server} holds nothing of {app.Name}'s. Install {app.Name} there first, or update it there.");
}
