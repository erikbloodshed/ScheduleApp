using System.Globalization;
using System.Text;

namespace Tinapayan.Shared.Setup;

/// <summary>
/// PostgreSQL's password file, pgpass.conf: a line per account, <c>host:port:database:user:password</c>, each field
/// <c>*</c> for any, a <c>:</c> or <c>\</c> in one escaped with <c>\</c>, and <c>#</c> starting a comment. Setup reads the
/// app's role's password from the installing user's own file (a developer's PC) and writes the postgres
/// account's into the one it keeps (the repository's docs/adr/0003).
/// </summary>
public static class PgPassRules
{
    /// <summary>A line's five fields, unescaped, or null for a comment, a blank line or one that isn't a whole entry.</summary>
    public static IReadOnlyList<string>? Fields(string line)
    {
        if (line.Length == 0 || line[0] == '#')
        {
            return null;
        }

        var fields = new List<string>();
        var field = new StringBuilder();
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '\\' && i + 1 < line.Length)
            {
                field.Append(line[++i]);
            }
            else if (c == ':' && fields.Count < 4)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }

        fields.Add(field.ToString());
        return fields.Count == 5 ? fields : null;
    }

    /// <summary>
    /// The password the first line matching the account gives, as libpq picks it (a field of <c>*</c> matches anything),
    /// or null when no line does.
    /// </summary>
    public static string? PasswordOf(IEnumerable<string> lines, string host, int port, string database, string user)
    {
        string[] wanted = [host, port.ToString(CultureInfo.InvariantCulture), database, user];
        foreach (var line in lines)
        {
            if (Fields(line) is { } fields
                && Enumerable.Range(0, 4).All(i => fields[i] == "*" || string.Equals(fields[i], wanted[i], StringComparison.Ordinal))
                && fields[4].Length > 0)
            {
                return fields[4];
            }
        }

        return null;
    }

    /// <summary>The line for an account, each field escaped.</summary>
    public static string Line(string host, string port, string database, string user, string password) =>
        string.Join(":", new[] { host, port, database, user, password }.Select(Field));

    /// <summary>A field as the file writes it.</summary>
    public static string Field(string field) => field.Replace("\\", "\\\\").Replace(":", "\\:");
}
