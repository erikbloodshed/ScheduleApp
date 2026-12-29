using System.Globalization;
using System.Security.Cryptography;

namespace Tinapayan.Shared.Core.Rules;

/// <summary>
/// A certificate's fingerprint, as a server with a certificate of its own shows it and the apps that call it pin it: its SHA-256, as upper-case hex pairs joined by
/// colons. The server prints it; each PC compares the one it's shown with it, and keeps it.
/// </summary>
public static class FingerprintRules
{
    public static string Of(byte[] rawCertificate) =>
        string.Join(':', SHA256.HashData(rawCertificate).Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    /// <summary>Whether two fingerprints are the same, however they were typed: colons, spaces and case aside.</summary>
    public static bool Same(string? first, string? second) =>
        first is not null && second is not null && Plain(first).Length > 0 && Plain(first) == Plain(second);

    private static string Plain(string fingerprint) =>
        new([.. fingerprint.Where(char.IsAsciiHexDigit).Select(char.ToUpperInvariant)]);
}
