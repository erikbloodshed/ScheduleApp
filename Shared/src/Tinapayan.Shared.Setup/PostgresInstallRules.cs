using System.Globalization;

namespace Tinapayan.Shared.Setup;

/// <summary>
/// Installing PostgreSQL 19 for the app (the repository's docs/adr/0003): EDB's installer, unattended, on its own port (5432), with
/// pgAdmin and the command-line tools but not Stack Builder; and the postgres password kept, for this PC's administrators
/// alone, before it's installed with it.
/// </summary>
public static class PostgresInstallRules
{
    /// <summary>The file a setup keeps the postgres password in (KeptPassword).</summary>
    public const string KeptFile = "pgpass.conf";

    /// <summary>The value in its registry key that says it's kept.</summary>
    public const string KeptValue = "PostgresPasswordKept";

    /// <summary>
    /// EDB's installer's command line, with nothing to ask and no window. A password's backslashes at its end are doubled,
    /// so the closing quote stays a quote (Windows' rule for a command line's arguments).
    /// </summary>
    public static string InstallerArguments(int port, string password) =>
        "--mode unattended --unattendedmodeui none --install_runtimes 1 --disable-components stackbuilder"
        + " --serverport " + port.ToString(CultureInfo.InvariantCulture)
        + " --superpassword \"" + password + new string('\\', password.Length - password.TrimEnd('\\').Length) + "\"";

    /// <summary>The same, one argument each, for a program run with its arguments as a list (which quotes each itself).</summary>
    public static IReadOnlyList<string> InstallerArgumentList(int port, string password) =>
    [
        "--mode", "unattended", "--unattendedmodeui", "none", "--install_runtimes", "1", "--disable-components", "stackbuilder",
        "--serverport", port.ToString(CultureInfo.InvariantCulture), "--superpassword", password,
    ];

    /// <summary>
    /// The same installer's, for its command-line tools alone (psql, pg_dump, pg_restore): no server, so no port and no
    /// password, on a PC that opens another's database.
    /// </summary>
    public static IReadOnlyList<string> ToolsArgumentList { get; } =
    [
        "--mode", "unattended", "--unattendedmodeui", "none", "--install_runtimes", "1",
        "--enable-components", "commandlinetools", "--disable-components", "server,pgAdmin,stackbuilder",
    ];

    /// <summary>The kept file's line: any port, as this PC has one PostgreSQL 19, whatever port it's on.</summary>
    public static string KeptLine(string password) => PgPassRules.Line("localhost", "*", "*", "postgres", password);

    /// <summary>
    /// Why a typed password can't be taken, or null: one with a double quote can't reach PostgreSQL's installer whole on a
    /// command line.
    /// </summary>
    public static string? PasswordProblem(string password) =>
        password.Contains('"', StringComparison.Ordinal)
            ? "A password here can't hold a double quote (\"). Change it in PostgreSQL first (pgAdmin), then run setup again."
            : null;
}
