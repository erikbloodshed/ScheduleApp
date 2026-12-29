using System.Text.RegularExpressions;

namespace Tinapayan.Shared.Setup;

/// <summary>
/// The lines of PostgreSQL's pg_hba.conf that let an app's role in from the shop's other PCs (the repository's docs/adr/0005):
/// from the PC's own subnets, encrypted, with its password. Two for each app that's let in, so one app's are taken away
/// without the others', and any other role, postgres among them, is still let in from the PC itself alone.
/// </summary>
public static partial class NetworkAccessRules
{
    /// <summary>The end of a line setup wrote, which says what it's for and whose it is.</summary>
    private const string Mark = "# The shop's other PCs, by its setup";

    // The PC's own subnets, which PostgreSQL on Windows takes for its IPv4 ones alone, and IPv6's addresses of one network
    // (link-local), which is what Windows often finds a PC of that network by first, from its name.
    private static readonly string[] From = ["samenet", "fe80::/10"];

    /// <summary>What pg_hba_file_rules answers, as SQL, of how many of setup's lines for the role PostgreSQL has read.</summary>
    public static string CountSql(string role) =>
        $"count(*) FILTER (WHERE type = 'hostssl' AND user_name = '{{{role}}}' AND address IN ('samenet', 'fe80::'))";

    /// <summary>How many lines let a role in.</summary>
    public static int LineCount => From.Length;

    public static IReadOnlyList<string> Lines(string role) => [.. From.Select(from => $"hostssl all {role} {from} scram-sha-256 {Mark}")];

    /// <summary>Whether the file lets the role in from other PCs, by a line of setup's or of the script before it.</summary>
    public static bool LetsIn(string? file, string role) => LinesOf(file).Intersect(Lines(role), StringComparer.Ordinal).Any() || LetsInByScript(file, role);

    /// <summary>
    /// Whether the file lets the role in by the line the apps' Setup-Network.ps1 wrote before setup did it: to the database
    /// the app had to itself, encrypted or not. <see cref="With"/> has setup's lines in its place.
    /// </summary>
    public static bool LetsInByScript(string? file, string role) => LinesOf(file).Any(line => IsScripts(line, role));

    /// <summary>Whether the file lets any app's role in from other PCs, by a line of setup's.</summary>
    public static bool LetsAnyIn(string? file) => LinesOf(file).Any(line => line.EndsWith(Mark, StringComparison.Ordinal));

    /// <summary>The file with the role's lines last, those it hasn't already, and its other lines as they were, but for the script's.</summary>
    public static string With(string file, string role)
    {
        file = WithoutScripts(file, role);
        var end = file.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var missing = Lines(role).Except(LinesOf(file), StringComparer.Ordinal).ToList();
        return missing.Count == 0 ? file
            : file + (file.Length == 0 || file.EndsWith('\n') ? "" : end) + string.Concat(missing.Select(line => line + end));
    }

    /// <summary>The file without the role's lines, its other lines as they were.</summary>
    public static string Without(string file, string role)
    {
        var lines = Lines(role);
        return string.Join('\n', WithoutScripts(file, role).Split('\n').Where(line => !lines.Contains(line.Trim(), StringComparer.Ordinal)));
    }

    // The script's line, with the comment it wrote above it.
    private static string WithoutScripts(string file, string role)
    {
        var lines = file.Split('\n');
        return string.Join('\n', lines.Where((line, at) => !IsScripts(line, role)
            && !(line.Contains("(scripts/Setup-Network.ps1)", StringComparison.Ordinal) && at + 1 < lines.Length && IsScripts(lines[at + 1], role))));
    }

    private static bool IsScripts(string line, string role) => ScriptsLine().Match(line) is { Success: true } match && match.Groups[1].Value == role;

    [GeneratedRegex(@"^\s*host\s+\S+\s+(\S+)\s+samenet\s+scram-sha-256\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex ScriptsLine();

    private static IEnumerable<string> LinesOf(string? file) => (file ?? "").Split('\n').Select(line => line.Trim());
}
