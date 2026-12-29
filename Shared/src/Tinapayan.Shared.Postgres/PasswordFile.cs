using System.Text;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// PostgreSQL's password file, which Npgsql, psql, pg_dump and pg_restore read when a connection string carries no
/// password: %APPDATA%\postgresql\pgpass.conf on Windows, ~/.pgpass elsewhere, or the file PGPASSFILE names. Each line is
/// host:port:database:user:password, a field * for any, with : and \ in a field escaped by a \. The first line that
/// matches a connection gives its password.
/// </summary>
public static class PasswordFile
{
    /// <summary>The file Npgsql reads when the connection string names none: PGPASSFILE's, else the Windows user's own.</summary>
    public static string DefaultPath() =>
        Environment.GetEnvironmentVariable("PGPASSFILE") is { Length: > 0 } named ? named
        : OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".pgpass");

    /// <summary>The password the first line matching the connection gives, or null when no line does or there's no file.</summary>
    public static string? Find(string path, string host, int port, string database, string user) =>
        File.Exists(path) ? Find(File.ReadAllLines(path), host, port, database, user) : null;

    /// <inheritdoc cref="Find(string, string, int, string, string)"/>
    public static string? Find(IEnumerable<string> lines, string host, int port, string database, string user)
    {
        var portText = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var line in lines)
        {
            if (Fields(line) is [var lineHost, var linePort, var lineDatabase, var lineUser, var password]
                && Matches(lineHost, host) && Matches(linePort, portText) && Matches(lineDatabase, database) && Matches(lineUser, user))
            {
                return password;
            }
        }

        return null;

        static bool Matches(string field, string value) => field == "*" || field == value;
    }

    /// <summary>
    /// <paramref name="lines"/> with the user's password for every database on the server set to
    /// <paramref name="password"/>: a line of its own, first, in place of one there was for the same host, port and user,
    /// so it's the one found. Every other line stays as it was.
    /// </summary>
    public static List<string> WithPassword(IEnumerable<string> lines, string host, int port, string user, string password)
    {
        var portText = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var line = string.Join(':', Escape(host), portText, "*", Escape(user), Escape(password));
        return [line, .. lines.Where(other => !(Fields(other) is [var otherHost, var otherPort, "*", var otherUser, _]
            && otherHost == host && otherPort == portText && otherUser == user))];
    }

    /// <summary>
    /// Keeps the user's password in the file at <paramref name="path"/> (<see cref="WithPassword"/>), making it and its
    /// folder when they aren't there. Elsewhere than on Windows it's readable by its owner alone, or libpq ignores it.
    /// </summary>
    public static void Keep(string path, string host, int port, string user, string password)
    {
        var existing = File.Exists(path) ? File.ReadAllLines(path) : [];
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllLines(path, WithPassword(existing, host, port, user, password), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>A field as the file writes it: : and \ escaped by a \.</summary>
    public static string Escape(string field) => field.Replace(@"\", @"\\", StringComparison.Ordinal).Replace(":", @"\:", StringComparison.Ordinal);

    /// <summary>A line's fields, unescaped; none for a comment or a blank line.</summary>
    private static List<string> Fields(string line)
    {
        List<string> fields = [];
        if (line.Length == 0 || line[0] == '#')
        {
            return fields;
        }

        var field = new StringBuilder();
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\' && i + 1 < line.Length)
            {
                field.Append(line[++i]);
            }
            else if (line[i] == ':' && fields.Count < 4)
            {
                fields.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(line[i]);
            }
        }

        fields.Add(field.ToString().TrimEnd('\r'));
        return fields;
    }
}
