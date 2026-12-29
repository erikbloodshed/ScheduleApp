namespace Tinapayan.Shared.Setup;

/// <summary>
/// PostgreSQL 19's port on a PC of the shop's: its own, 5432, which the app's settings (appsettings.json, built into it) and
/// the app's API's reach it on, so setup installs it there and checks it there. Something else listening there already
/// stops setup before it installs anything (the repository's docs/adr/0003).
/// </summary>
public static class PostgresPortRules
{
    public const int Default = 5432;

    /// <summary>Why an installed PostgreSQL 19 can't be used as it is, or null: it listens on another port.</summary>
    public static string? PortProblem(int? listening) =>
        listening is { } port && port != Default
            ? $"PostgreSQL 19 on this PC listens on port {port}, but the app reaches it on {Default}. Set its port back to {Default} (postgresql.conf), then run setup again."
            : null;

    /// <summary>
    /// The port PostgreSQL 19 listens on, from its data folder: the running server's, on postmaster.pid's fourth line;
    /// else the one it starts on, postgresql.auto.conf's port over postgresql.conf's, the last line of each that sets it,
    /// and 5432, PostgreSQL's own, where neither does. Only where neither file could be read, the port its installation
    /// recorded (<paramref name="registered"/>), which goes stale: EDB's installer writes it once, and a move to a new
    /// major version (installed beside the old one on 5433, then moved to 5432) leaves the old one there.
    /// </summary>
    public static int? ListeningPort(string? postmasterPid, string? autoConf, string? conf, int? registered)
    {
        if (postmasterPid?.Split('\n') is { Length: >= 4 } pid && int.TryParse(pid[3].Trim(), out var running))
        {
            return running;
        }

        if (autoConf is null && conf is null)
        {
            return registered;
        }

        return PortSet(autoConf) ?? PortSet(conf) ?? Default;
    }

    // The port a configuration file sets, the last line that does (a later one overrides an earlier), or null.
    private static int? PortSet(string? file)
    {
        int? port = null;
        foreach (var line in (file ?? "").Split('\n'))
        {
            var setting = line.Split('#')[0].Trim();
            var equals = setting.IndexOf('=', StringComparison.Ordinal);
            var name = equals < 0 ? setting.Split(' ', '\t')[0] : setting[..equals].Trim();
            var value = equals < 0 ? setting[name.Length..].Trim() : setting[(equals + 1)..].Trim();
            if (string.Equals(name, "port", StringComparison.OrdinalIgnoreCase) && int.TryParse(value.Trim('\''), out var set))
            {
                port = set;
            }
        }

        return port;
    }

    /// <summary>What stops setup installing PostgreSQL: something else listens on its port.</summary>
    public const string PortTakenText =
        "Something else on this PC listens on port 5432, PostgreSQL's own, where the app reaches it: another PostgreSQL, often. Stop or uninstall it, then run setup again.";
}
