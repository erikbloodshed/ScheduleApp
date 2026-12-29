using System.Net.Http.Headers;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization.Metadata;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.UseCases.Wire;

namespace ScheduleApp.Client.Connection;

/// <summary>
/// The app's line to ScheduleApp Server (docs/adr/0002, docs/adr/0003): HTTPS to its address, refusing any certificate but the one
/// this PC trusts, each request with the app's version and the session's token, and each failure the server answers thrown
/// again as the same exception it was there. Every use case's client sends through it.
/// </summary>
public sealed class ServerConnection : IDisposable
{
    private readonly HttpClient _http;
    private readonly ServerOptions _options;
    private readonly SessionToken _session;
    private string? _lastSeenFingerprint;

    /// <summary>The connection over the network, its certificate checked against <paramref name="trust"/>.</summary>
    public ServerConnection(ServerOptions options, IServerTrust trust, SessionToken session)
        : this(options, session, handler: null, trust)
    {
    }

    /// <summary>A connection through <paramref name="handler"/> (the tests' in-memory server), no certificate checked.</summary>
    public ServerConnection(ServerOptions options, SessionToken session, HttpMessageHandler? handler, IServerTrust? trust = null)
    {
        _options = options;
        _session = session;
        Trust = trust;
        _http = new HttpClient(handler ?? PinnedHandler(), disposeHandler: true) { BaseAddress = options.Address, Timeout = TimeSpan.FromSeconds(100) };
        _http.DefaultRequestHeaders.Add(WireHeaders.AppVersion, options.AppVersion);
    }

    public ServerOptions Options => _options;

    public IServerTrust? Trust { get; }

    /// <summary>A handler that refuses any certificate but the trusted one: SignalR's connection takes one too.</summary>
    public SocketsHttpHandler PinnedHandler() => new()
    {
        SslOptions = new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = CheckCertificate },
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    /// <summary>Whether <paramref name="certificate"/> is the one this PC trusts, remembering what was shown either way.</summary>
    public bool CheckCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        if (certificate is null)
        {
            return false;
        }

        var seen = FingerprintRules.Of(certificate.GetRawCertData());
        _lastSeenFingerprint = seen;
        return ViewStateServerTrust.Matches(Trust?.TrustedFingerprint(_options.Address), seen);
    }

    public Task<T> GetAsync<T>(string path, JsonTypeInfo<T> result, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, path), result, cancellationToken);

    public Task<T> PostAsync<TBody, T>(string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<T> result, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, bodyType) }, result, cancellationToken);

    public Task PostAsync<TBody>(string path, TBody body, JsonTypeInfo<TBody> bodyType, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body, bodyType) }, cancellationToken);

    public Task PutAsync<TBody>(string path, TBody body, JsonTypeInfo<TBody> bodyType, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body, bodyType) }, cancellationToken);

    public Task PostAsync(string path, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path), cancellationToken);

    public Task DeleteAsync(string path, CancellationToken cancellationToken) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Delete, path), cancellationToken);

    private async Task<T> SendAsync<T>(HttpRequestMessage request, JsonTypeInfo<T> result, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(request, cancellationToken);
        return await response.Content.ReadFromJsonAsync(result, cancellationToken)
            ?? throw new InvalidOperationException($"ScheduleApp Server sent nothing back for {request.RequestUri}.");
    }

    private async Task SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await SendRawAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using (request)
        {
            if (_session.Token is { } token)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            HttpResponseMessage response;
            try
            {
                response = await _http.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException) when (_lastSeenFingerprint is { } seen && !CertificateTrusted(seen))
            {
                throw new UntrustedServerException(_options.Name, seen, Trust?.TrustedFingerprint(_options.Address) is not null);
            }
            catch (HttpRequestException exception)
            {
                throw new ServerUnreachableException(ServerUnreachableException.TextFor(_options.Name), exception);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new ServerUnreachableException(ServerUnreachableException.TextFor(_options.Name), exception);
            }

            if (response.IsSuccessStatusCode)
            {
                return response;
            }

            using (response)
            {
                throw await FailureOfAsync(response, cancellationToken);
            }
        }
    }

    private bool CertificateTrusted(string seen) => ViewStateServerTrust.Matches(Trust?.TrustedFingerprint(_options.Address), seen);

    private async Task<Exception> FailureOfAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ApiError? error = null;
        try
        {
            error = await response.Content.ReadFromJsonAsync(WireJson.Default.ApiError, cancellationToken);
        }
        catch (System.Text.Json.JsonException)
        {
            // Not one of the server's own answers: said by its status below.
        }

        var text = error?.Error ?? $"ScheduleApp Server answered {(int)response.StatusCode} {response.ReasonPhrase}.";
        switch (error?.Kind)
        {
            case ApiErrorKind.NotSignedIn:
                _session.End();
                return new NotSignedInException(text);
            case ApiErrorKind.NoRight:
                return new NoRightException(text);
            case ApiErrorKind.SavedSince:
                return new SavedSinceException(text);
            case ApiErrorKind.Rule:
                return new BusinessRuleException(text);
            default:
                return new ServerFailedException(text);
        }
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>ScheduleApp Server failed at something that's no refusal (a bug, or its database): its words, as it logged the rest.</summary>
public sealed class ServerFailedException : Exception
{
    public ServerFailedException()
    {
    }

    public ServerFailedException(string message)
        : base(message)
    {
    }

    public ServerFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
