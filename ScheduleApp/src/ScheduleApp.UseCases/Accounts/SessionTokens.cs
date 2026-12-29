using System.Security.Cryptography;
using System.Text;

namespace ScheduleApp.UseCases.Accounts;

/// <summary>A session's token (docs/plan/server.md): random, and kept by the server only as its SHA-256 hash.</summary>
public static class SessionTokens
{
    public static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public static byte[] HashOf(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
