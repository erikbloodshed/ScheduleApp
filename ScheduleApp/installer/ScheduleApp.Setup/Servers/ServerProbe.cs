using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// Checks the ScheduleApp Server at an address (docs/adr/0026): its <c>/status</c> over HTTPS, which anyone may read, gives its
/// version, and the connection its certificate, whose fingerprint setup shows for comparing with Settings → Server Certificate's.
/// Nothing is sent but the request, so the certificate is taken as it is: whether it's trusted is the person's to say,
/// by its fingerprint (docs/adr/0003). One the app on this PC trusts already must be that one.
/// </summary>
public static class ServerProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    /// <param name="address">The address, as <see cref="ServerAddressRules.TryNormalize"/> made it.</param>
    /// <param name="trusted">A fingerprint the app trusts already: a server with another certificate isn't taken.</param>
    public static async Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct)
    {
        string? fingerprint = null;
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                fingerprint = certificate is null ? null : FingerprintRules.Of(certificate.GetRawCertData());
                return fingerprint is not null && (trusted is null || FingerprintRules.Same(trusted, fingerprint));
            },
        };
        using var client = new HttpClient(handler) { Timeout = Timeout };
        try
        {
            using var response = await client.GetAsync(new Uri(new Uri(address), "/status"), ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ServerCheck.Failed(address, $"Something at {address} answered, but not as ScheduleApp Server does.");
            }

            var status = Read(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
            return status?.App == "ScheduleApp" && fingerprint is not null
                ? new ServerCheck(address, ServerCheck.NameIn(address), status.Version, fingerprint, null)
                : ServerCheck.Failed(address, $"Something at {address} answered, but it isn't ScheduleApp Server.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ServerCheck.Failed(address, NoAnswer(address));
        }
        catch (HttpRequestException) when (trusted is not null && fingerprint is not null && !FingerprintRules.Same(trusted, fingerprint))
        {
            return ServerCheck.Failed(address,
                $"The server at {address} has another certificate than the one this PC trusts ({trusted}). Compare it with Settings → Server Certificate's on the server's PC.");
        }
        catch (HttpRequestException)
        {
            return ServerCheck.Failed(address, NoAnswer(address));
        }
    }

    private static string NoAnswer(string address) =>
        $"No ScheduleApp Server answered at {address}. Check the server's PC is on, ScheduleApp Server is running there, and both PCs' networks are Private in Windows' settings.";

    private static StatusAnswer? Read(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, StatusJson.Default.StatusAnswer);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>ScheduleApp Server's <c>/status</c> (ServerStatus, in UseCases): which app, its version, its wire's version.</summary>
internal sealed record StatusAnswer(string? App, string? Version, int ApiVersion);

/// <summary>The JSON of <see cref="StatusAnswer"/>, made as it's built: setup is compiled ahead of time (docs/adr/0026).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(StatusAnswer))]
internal sealed partial class StatusJson : JsonSerializerContext;
