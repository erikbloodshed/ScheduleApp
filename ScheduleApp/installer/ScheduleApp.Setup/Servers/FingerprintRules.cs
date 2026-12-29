using System.Globalization;
using System.Security.Cryptography;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// A certificate's fingerprint as ScheduleApp shows and pins it (docs/adr/0003): its SHA-256, as upper-case hex pairs joined by
/// colons. ApplicationCore's FingerprintRules again, as setup references none of the app's layers:
/// SetupFindsTheServerTests checks the two agree on ScheduleApp Server's own certificate.
/// </summary>
public static class FingerprintRules
{
    public static string Of(byte[] rawCertificate) =>
        string.Join(":", SHA256.HashData(rawCertificate).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    /// <summary>Whether two fingerprints are the same, however they were typed: colons, spaces and case aside.</summary>
    public static bool Same(string? first, string? second) =>
        first is not null && second is not null && Plain(first).Length > 0 && string.Equals(Plain(first), Plain(second), StringComparison.Ordinal);

    private static string Plain(string fingerprint) =>
        new([.. fingerprint.Where(Uri.IsHexDigit).Select(char.ToUpperInvariant)]);
}
