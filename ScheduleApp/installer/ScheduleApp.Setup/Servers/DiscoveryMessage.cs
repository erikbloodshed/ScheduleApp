using System.Globalization;
using System.Text;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// The question setup broadcasts on the shop's network, and ScheduleApp Server's answer (docs/adr/0026): 256 bytes starting
/// <c>ScheduleApp?1</c>, answered with <c>ScheduleApp!1</c>, the PC's name and the HTTPS port, on UDP port 5294.
/// ScheduleApp Server's DiscoveryResponder writes the same; SetupFindsTheServerTests checks the two agree.
/// </summary>
public static class DiscoveryMessage
{
    public const int Port = ServerAddressRules.DefaultPort;

    public const int RequestLength = 256;

    private const string Question = "ScheduleApp?1\n";

    private const string Answer = "ScheduleApp!1\n";

    /// <summary>The question: padded with zeros to its length, so an answer is never the larger.</summary>
    public static byte[] Request()
    {
        var request = new byte[RequestLength];
        Encoding.ASCII.GetBytes(Question, 0, Question.Length, request, 0);
        return request;
    }

    /// <summary>The PC and HTTPS port an answer names, or null for anything that isn't a ScheduleApp Server's answer.</summary>
    public static (string Pc, int Port)? ParseAnswer(byte[] answer, int length)
    {
        if (length <= Answer.Length || length > RequestLength)
        {
            return null;
        }

        var text = Encoding.ASCII.GetString(answer, 0, length);
        if (!text.StartsWith(Answer, StringComparison.Ordinal))
        {
            return null;
        }

        string? pc = null;
        int? port = null;
        foreach (var line in text.Substring(Answer.Length).Split('\n'))
        {
            if (line.StartsWith("pc=", StringComparison.Ordinal) && IsPcName(line.Substring(3)))
            {
                pc = line[3..];
            }
            else if (line.StartsWith("port=", StringComparison.Ordinal)
                     && int.TryParse(line.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                     && number is > 0 and < 65536)
            {
                port = number;
            }
        }

        return pc is not null && port is { } found ? (pc, found) : null;
    }

    // A Windows computer name: letters, digits and hyphens, up to 63 (a DNS label).
    private static bool IsPcName(string name) =>
        name.Length is > 0 and <= 63 && name.All(c => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
}
