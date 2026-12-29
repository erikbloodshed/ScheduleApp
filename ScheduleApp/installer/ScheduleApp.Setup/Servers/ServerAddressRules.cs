using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// ScheduleApp Server's address as setup takes it and writes it into installation.ini (docs/adr/0002): <c>https://</c>, the
/// server PC's name, and its port. A PC's name alone (<c>office-pc</c>) is made into one.
/// </summary>
public static class ServerAddressRules
{
    /// <summary>The port ScheduleApp Server listens on (docs/plan/server.md), TCP for HTTPS and UDP for who's there (ADR 0026).</summary>
    public const int DefaultPort = 5294;

    /// <summary>The address on the server's own PC.</summary>
    public const string OnThisPc = "https://localhost:5294";

    /// <summary>
    /// The address typed, as setup keeps it (<c>office-pc</c>, <c>office-pc:5294</c> and <c>HTTPS://Office-PC/</c> are all
    /// <c>https://office-pc:5294</c>), or why it isn't one.
    /// </summary>
    public static bool TryNormalize(string? typed, [NotNullWhen(true)] out string? address, [NotNullWhen(false)] out string? problem)
    {
        address = null;
        var text = (typed ?? "").Trim();
        if (text.Length == 0)
        {
            problem = "Type ScheduleApp Server's address: the server PC's name, such as office-pc.";
            return false;
        }

        if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            problem = "ScheduleApp Server is reached over https://, never http://.";
            return false;
        }

        var withScheme = text.Contains("://", StringComparison.Ordinal) ? text : "https://" + text;
        if (!Uri.TryCreate(withScheme, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Length == 0
            || uri.PathAndQuery.Trim('/').Length > 0
            || uri.UserInfo.Length > 0)
        {
            problem = $"\"{text}\" isn't an address ScheduleApp Server can have. Type the server PC's name, such as office-pc.";
            return false;
        }

        // https's default port is taken for none typed: ScheduleApp Server listens on its own.
        var port = uri.IsDefaultPort ? DefaultPort : uri.Port;
        address = string.Format(CultureInfo.InvariantCulture, "https://{0}:{1}", uri.Host.ToLowerInvariant(), port);
        problem = null;
        return true;
    }

    /// <summary>The address of the server on the PC named <paramref name="pcName"/>, answering on <paramref name="port"/>.</summary>
    public static string ForPc(string pcName, int port = DefaultPort) =>
        string.Format(CultureInfo.InvariantCulture, "https://{0}:{1}", pcName.Trim().ToLowerInvariant(), port);

    /// <summary>Whether two addresses are the same server, however each was typed.</summary>
    public static bool Same(string? first, string? second) =>
        TryNormalize(first, out var one, out _) && TryNormalize(second, out var other, out _)
        && string.Equals(one, other, StringComparison.Ordinal);
}
