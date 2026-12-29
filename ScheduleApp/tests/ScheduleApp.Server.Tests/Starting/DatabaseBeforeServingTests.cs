using System.Net;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Setup.Windows;

namespace ScheduleApp.Server.Tests.Starting;

/// <summary>
/// The server started before PostgreSQL takes connections, as after a power cut: it waits for it, however long that takes,
/// and serves only once the database is up to date. A failure waiting won't change stops it, and it stays stopped.
/// </summary>
public sealed class DatabaseBeforeServingTests : IDisposable
{
    private const string StillStarting = "57P03";
    private const string WrongPassword = "28P01";

    private readonly WatchedLog _log = new();

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    [Test]
    public async Task PostgreSQL_still_recovering_is_waited_for_until_it_answers()
    {
        await using var postgres = new RefusingPostgres(StillStarting, StillStarting, WrongPassword);
        using var server = ServerOn(postgres.Port);
        var stopped = Lifetime(server).ApplicationStopped;

        await ServerHost.RunAsync(server).WaitAsync(TimeSpan.FromMinutes(1), Cancellation);

        postgres.Asked.Should().Be(3, "it asks again while PostgreSQL starts, and not after a refusal waiting won't change");
        _log.Of(LogLevel.Warning).Should().ContainSingle("it says once that it waits, not at every try").Which.Should().Contain("the database system is starting up");
        _log.Of(LogLevel.Error).Should().ContainSingle().Which.Should().Contain(WrongPassword);
        stopped.IsCancellationRequested.Should().BeTrue("Windows leaves a service that stopped as it is, and starts again one that crashed");
    }

    [Test]
    public async Task Why_it_stopped_is_in_its_log_file_where_setup_reads_it()
    {
        var folder = Path.Combine(Path.GetTempPath(), "scheduleapp-starting-tests", Guid.NewGuid().ToString("N"));
        var began = DateTimeOffset.Now;
        await using var postgres = new RefusingPostgres(WrongPassword);
        await using (var file = ServerLogFile.Open(ServiceLog.FolderIn(folder)))
        {
            using var server = ServerOn(postgres.Port, logging => logging.WriteTo(file));
            await ServerHost.RunAsync(server).WaitAsync(TimeSpan.FromMinutes(1), Cancellation);
        }

        ServiceLog.Why(ServiceLog.FolderIn(folder), began).Should().Contain(WrongPassword);
        Directory.Delete(folder, recursive: true);
    }

    [Test]
    public void The_log_is_in_the_data_folder_a_run_is_given_and_a_command_has_none()
    {
        ServerLogFile.FolderFor([@"--Server:DataFolder=C:\Given"]).Should().Be(ServiceLog.FolderIn(@"C:\Given"));
        ServerCommands.IsAsked([@"--Server:DataFolder=C:\Given"]).Should().BeFalse();
        ServerCommands.IsAsked(["--reset-password", "ana"]).Should().BeTrue();
        ServerCommands.IsAsked(["--update-database", @"--Server:DataFolder=C:\Given"]).Should().BeTrue();
    }

    [Test]
    public async Task PostgreSQL_that_isn_t_running_is_waited_for_until_the_server_is_stopped()
    {
        // A port held but not listened on, so nothing else can answer there: a connection to it is refused.
        using var closed = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        using var server = ServerOn(((IPEndPoint)closed.LocalEndPoint!).Port);
        var lifetime = Lifetime(server);

        var run = ServerHost.RunAsync(server);
        await _log.Warned.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        run.IsCompleted.Should().BeFalse("a refused connection isn't the end of the start");
        lifetime.StopApplication();

        await run.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
    }

    [Test]
    public async Task PostgreSQL_lost_again_before_any_update_had_begun_is_waited_for_again()
    {
        var updater = new Updater((_, _) => throw Lost(), (_, _) => Task.CompletedTask);

        (await ServesAsync(updater)).Should().BeTrue();

        updater.Tries.Should().Be(2);
    }

    [Test]
    public async Task An_update_that_had_begun_is_never_begun_again()
    {
        var updater = new Updater((applying, _) =>
        {
            applying(1);
            throw Lost();
        });

        (await ServesAsync(updater)).Should().BeFalse();

        updater.Tries.Should().Be(1, "each try takes another backup of the whole database first");
    }

    [Test]
    public async Task A_database_the_server_refuses_stops_it_with_why_in_its_log()
    {
        var updater = new Updater((_, _) => throw new BusinessRuleException("A newer version updated this database."));

        (await ServesAsync(updater)).Should().BeFalse();

        updater.Tries.Should().Be(1);
        _log.Of(LogLevel.Error).Should().ContainSingle().Which.Should().Contain("A newer version updated this database.");
    }

    [Test]
    public async Task An_update_under_way_is_cut_short_by_a_stop()
    {
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = HostWith(new Updater((_, cancellationToken) =>
        {
            begun.SetResult();
            return Task.Delay(Timeout.Infinite, cancellationToken);
        }));
        var lifetime = Lifetime(host);

        var run = ServerHost.RunAsync(host);
        await begun.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        lifetime.StopApplication();

        // Windows waits half a minute for a service to stop, and then says it has, whatever its program is still doing.
        await run.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
    }

    public void Dispose() => _log.Dispose();

    private static IHostApplicationLifetime Lifetime(IHost host) => host.Services.GetRequiredService<IHostApplicationLifetime>();

    // PostgreSQL gone in the middle of a question, as EF Core passes it on.
    private static InvalidOperationException Lost() =>
        new("An exception has been raised that is likely due to a transient failure.", new NpgsqlException("Exception while reading from stream", new IOException()));

    // ScheduleApp Server itself, as its program builds it, with PostgreSQL on that port.
    private WebApplication ServerOn(int port, Action<ILoggingBuilder>? logTo = null) => ServerHost.Build(
        [
            $"--Server:DataFolder={Path.Combine(Path.GetTempPath(), "scheduleapp-starting-tests")}",
            $"--ConnectionStrings:Default=Host=127.0.0.1;Port={port};Database=any;Username=any;Password=any;SSL Mode=Disable;GSS Encryption Mode=Disable",
        ],
        builder =>
        {
            builder.Logging.ClearProviders().AddProvider(_log);
            logTo?.Invoke(builder.Logging);
            builder.Services.AddHostedService<DatabaseBeforeServing>();
        });

    // Whether a server whose database is made ready by the updater gets as far as serving. One that does is stopped then.
    private async Task<bool> ServesAsync(Updater updater)
    {
        using var host = HostWith(updater);
        var serving = host.Services.GetRequiredService<Serving>();
        await ServerHost.RunAsync(host).WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        return serving.Started;
    }

    private IHost HostWith(Updater updater)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Logging.AddProvider(_log);
        builder.Services.AddSingleton<IDatabaseUpdater>(updater);
        builder.Services.AddSingleton<Serving>().AddHostedService(provider => provider.GetRequiredService<Serving>());
        builder.Services.AddHostedService<DatabaseBeforeServing>();
        return builder.Build();
    }

    private sealed class Updater(params Func<Action<int>, CancellationToken, Task>[] tries) : IDatabaseUpdater
    {
        public int Tries { get; private set; }

        public async Task<DatabaseUpdate> UpdateAsync(Action<int>? applying, CancellationToken cancellationToken)
        {
            await tries[Tries++](applying!, cancellationToken);
            return new DatabaseUpdate(0, null, Created: false);
        }
    }

    private sealed class Serving(IHostApplicationLifetime lifetime) : IHostedService
    {
        public bool Started { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            lifetime.StopApplication();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class WatchedLog : ILoggerProvider, ILogger
    {
        private readonly TaskCompletionSource _warned = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<(LogLevel Level, string Text)> _entries = [];

        public Task Warned => _warned.Task;

        public IReadOnlyList<string> Of(LogLevel level)
        {
            lock (_entries)
            {
                return [.. _entries.Where(e => e.Level == level).Select(e => e.Text)];
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            lock (_entries)
            {
                _entries.Add((logLevel, $"{formatter(state, exception)} {exception?.Message}"));
            }

            if (logLevel == LogLevel.Warning)
            {
                _warned.TrySetResult();
            }
        }

        public void Dispose()
        {
            // Read after the server has ended.
        }
    }

    /// <summary>A port answering as PostgreSQL does when it refuses a connection: with each of the error codes in turn, the last from then on.</summary>
    private sealed class RefusingPostgres : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _closed = new();
        private readonly string[] _codes;
        private readonly Task _answering;

        public RefusingPostgres(params string[] codes)
        {
            _codes = codes;
            _listener.Start();
            _answering = AnswerAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        /// <summary>How many connections it has refused.</summary>
        public int Asked { get; private set; }

        public async ValueTask DisposeAsync()
        {
            await _closed.CancelAsync();
            try
            {
                await _answering;
            }
            catch (OperationCanceledException)
            {
                // Closed.
            }

            _listener.Dispose();
            _closed.Dispose();
        }

        private async Task AnswerAsync()
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync(_closed.Token);
                var code = _codes[Math.Min(Asked, _codes.Length - 1)];
                Asked++;
                var stream = client.GetStream();

                // What the client opens with, then an ErrorResponse: its severity, code and message.
                _ = await stream.ReadAsync(new byte[1024], _closed.Token);
                var message = code == StillStarting ? "the database system is starting up" : "refused";
                var fields = Encoding.ASCII.GetBytes($"SFATAL\0VFATAL\0C{code}\0M{message}\0\0");
                byte[] length = BitConverter.GetBytes(IPAddress.HostToNetworkOrder(fields.Length + sizeof(int)));
                await stream.WriteAsync(new byte[] { (byte)'E' }.Concat(length).Concat(fields).ToArray(), _closed.Token);
            }
        }
    }
}
