using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using ScheduleApp.Client.Connection;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Client.Changes;

/// <summary>
/// The app's line for ScheduleApp Server's changes (docs/adr/0005): a SignalR connection to <c>/hubs/changes</c>, made as someone
/// signs in and closed as the session ends, over the same pinned certificate as every request (docs/adr/0003). It
/// reconnects by itself after a break, however long, and says so (<see cref="Reconnected"/>), so the screens reload what
/// they may have missed. A first connection that fails is tried again every few seconds while someone is signed in.
/// </summary>
public sealed class ChangeFeedClient : IChangeNotices, IAsyncDisposable, IDisposable
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(10);

    private readonly ServerConnection _server;
    private readonly SessionToken _session;
    private readonly Func<HttpMessageHandler>? _testHandler;
    private readonly TimeSpan _retryEvery;
    private readonly Lock _lock = new();
    private HubConnection? _connection;
    private CancellationTokenSource? _starting;

    /// <param name="testHandler">The tests' in-memory server's handler, over long polling; null for the network.</param>
    /// <param name="retryEvery">How long it waits between tries, for a test to shorten.</param>
    public ChangeFeedClient(ServerConnection server, SessionToken session, Func<HttpMessageHandler>? testHandler = null, TimeSpan? retryEvery = null)
    {
        _server = server;
        _session = session;
        _testHandler = testHandler;
        _retryEvery = retryEvery ?? RetryEvery;
        _session.Started += OnStarted;
        _session.Ended += OnEnded;
        if (_session.Token is not null)
        {
            OnStarted();
        }
    }

    public event Action<ChangeArea, long>? Changed;

    public event Action? Reconnected;

    /// <summary>Whether the line is up: for a test to wait on.</summary>
    public bool IsConnected => _connection?.State == HubConnectionState.Connected;

    private void OnStarted()
    {
        CancellationTokenSource starting;
        lock (_lock)
        {
            _starting?.Cancel();
            _starting = starting = new CancellationTokenSource();
        }

        _ = StartAsync(starting.Token);
    }

    private void OnEnded()
    {
        lock (_lock)
        {
            _starting?.Cancel();
            _starting = null;
        }

        _ = StopAsync();
    }

    private async Task StartAsync(CancellationToken cancellationToken)
    {
        await StopAsync();
        var connection = Build();
        lock (_lock)
        {
            _connection = connection;
        }

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await connection.StartAsync(cancellationToken);
                return;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The server isn't there yet: the requests say so on the screens; this line tries again.
                try
                {
                    await Task.Delay(_retryEvery, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private async Task StopAsync()
    {
        HubConnection? connection;
        lock (_lock)
        {
            connection = _connection;
            _connection = null;
        }

        if (connection is not null)
        {
            await connection.DisposeAsync();
        }
    }

    private HubConnection Build()
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(_server.Options.Address, "/hubs/changes"), options =>
            {
                options.AccessTokenProvider = () => Task.FromResult(_session.Token);
                if (_testHandler is { } handler)
                {
                    options.HttpMessageHandlerFactory = _ => handler();
                    options.Transports = HttpTransportType.LongPolling;
                }
                else
                {
                    options.HttpMessageHandlerFactory = _ => _server.PinnedHandler();
                    options.WebSocketConfiguration = socket => socket.RemoteCertificateValidationCallback = _server.CheckCertificate;
                }
            })
            .AddJsonProtocol(json => json.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .WithAutomaticReconnect(new UntilItsBack(_retryEvery))
            .Build();
        connection.On<ChangeArea, long>("Changed", (area, id) => Changed?.Invoke(area, id));
        connection.Reconnected += _ =>
        {
            Reconnected?.Invoke();
            return Task.CompletedTask;
        };
        return connection;
    }

    /// <summary>Lets go of the session's events and closes the line without waiting: a container disposed as the app ends.</summary>
    public void Dispose()
    {
        _session.Started -= OnStarted;
        _session.Ended -= OnEnded;
        OnEnded();
    }

    public async ValueTask DisposeAsync()
    {
        _session.Started -= OnStarted;
        _session.Ended -= OnEnded;
        OnEnded();
        await StopAsync();
    }

    /// <summary>
    /// When a line that was lost is tried again: at once, after two seconds, then every so often until it's back or the
    /// session ends. SignalR makes four tries of its own, within 42 seconds, which the office PC starting again outlasts:
    /// the line stayed closed then, and the screens followed nobody until the next sign-in.
    /// </summary>
    private sealed class UntilItsBack(TimeSpan every) : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) => retryContext.PreviousRetryCount switch
        {
            0 => TimeSpan.Zero,
            1 => TimeSpan.FromSeconds(2),
            _ => every,
        };
    }
}
