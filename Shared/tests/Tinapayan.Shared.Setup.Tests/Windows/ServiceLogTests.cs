using System.Globalization;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// Why a service didn't start, said from its log (docs/adr/0003) before the install is put back, which takes a first
/// install's log away with its folder.
/// </summary>
public class ServiceLogTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-service-log-tests", Guid.NewGuid().ToString("N"));

    private string Data => Path.Combine(root, "PriceApi");

    private string LogFile => Path.Combine(ServiceLog.FolderIn(Data), "tinapayancafe-20261223.log");

    private TransactionContext Context(FakeWindows windows) => new(Path.Combine(root, "Rollback")) { RetryDelays = [], Windows = windows.Ports };

    [Test]
    public void The_last_error_of_this_run_is_said_with_its_failure_and_no_stack()
    {
        var now = DateTimeOffset.Now;
        Write(
            Line(now.AddMinutes(-5), "ERR", "An older run's"),
            Line(now, "ERR", "Hosting failed to start"),
            "Npgsql.PostgresException (0x80004005): 28P01: refused",
            "   at Npgsql.Internal.NpgsqlConnector.Open()",
            Line(now, "INF", "Application is shutting down..."));

        ServiceLog.Why(ServiceLog.FolderIn(Data), now.AddMinutes(-1)).Should().Be("Hosting failed to start: Npgsql.PostgresException (0x80004005): 28P01: refused");
    }

    [Test]
    public void A_warning_is_said_only_where_there_is_no_error()
    {
        var now = DateTimeOffset.Now;
        Write(Line(now, "WRN", "PostgreSQL isn't ready yet"), Line(now, "INF", "Waiting"));

        ServiceLog.Why(ServiceLog.FolderIn(Data), now.AddMinutes(-1)).Should().Be("PostgreSQL isn't ready yet");
    }

    [Test]
    public void What_was_behind_a_failure_is_said_too()
    {
        var now = DateTimeOffset.Now;
        Write(
            Line(now, "ERR", "Hosting failed to start"),
            "System.InvalidOperationException: An exception has been raised that is likely due to a transient failure.",
            " ---> Npgsql.NpgsqlException (0x80004005): Exception while reading from stream",
            " ---> System.IO.EndOfStreamException: Attempted to read past the end of the stream.",
            "   at Npgsql.Internal.NpgsqlReadBuffer.Ensure()",
            "   --- End of inner exception stack trace ---");

        ServiceLog.Why(ServiceLog.FolderIn(Data), now.AddMinutes(-1)).Should().Be(
            "Hosting failed to start: System.InvalidOperationException: An exception has been raised that is likely due to a transient failure. "
            + "Caused by: Npgsql.NpgsqlException (0x80004005): Exception while reading from stream. "
            + "Caused by: System.IO.EndOfStreamException: Attempted to read past the end of the stream.");
    }

    [Test]
    public void A_log_still_open_in_the_service_is_read_though_Windows_lists_an_old_time_for_it()
    {
        var now = DateTimeOffset.Now;
        Write(Line(now, "WRN", "PostgreSQL isn't ready yet"));
        File.SetLastWriteTimeUtc(LogFile, now.AddHours(-9).UtcDateTime);
        using var service = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.Read);

        ServiceLog.Why(ServiceLog.FolderIn(Data), now.AddMinutes(-1)).Should().Be("PostgreSQL isn't ready yet");
    }

    [Test]
    public async Task An_error_of_the_service_that_ran_before_isn_t_said_to_be_why_the_new_one_failed()
    {
        var windows = new FakeWindows();
        var service = StepFactory.Service(InstallIdentity.ForTest(TestApps.WithApi, "Log"));
        windows.Services.Add(service, ServiceState.Stopped);
        var context = Context(windows);

        // Logged since setup began, as its questions were asked, and before it starts the new one.
        var erred = context.ServiceStartedAt.AddMilliseconds(1);
        while (DateTimeOffset.Now <= erred)
        {
            await Task.Yield();
        }

        var before = Line(erred, "ERR", "GET /api/v1/menu failed");
        windows.Services.FailsToStart = _ =>
        {
            Write(before, Line(DateTimeOffset.Now.AddSeconds(1), "WRN", "PostgreSQL isn't ready yet"));
            throw new TimeoutException("The service didn't start within 2 minutes.");
        };

        var start = () => new StartServiceStep(service.Name, Data, "Starting it").RunAsync(context, null, Cancellation);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage("The service didn't start within 2 minutes. Its log says: PostgreSQL isn't ready yet");
    }

    [Test]
    public void A_service_that_logged_nothing_sends_the_reader_to_Windows_log()
    {
        ServiceLog.Explain("It stopped.", Data, Context(new FakeWindows())).Should().StartWith("It stopped. Its log, in ").And.Contain("Event Viewer");
    }

    [Test]
    public async Task A_first_install_whose_service_doesn_t_start_says_why_though_its_log_is_taken_away()
    {
        var windows = new FakeWindows();
        var service = StepFactory.Service(InstallIdentity.ForTest(TestApps.WithApi, "Log"));
        windows.Services.Add(service, ServiceState.Stopped);
        windows.Services.FailsToStart = _ =>
        {
            Write(Line(DateTimeOffset.Now.AddSeconds(1), "FTL", "The Price API stopped"), "System.IO.IOException: address already in use");
            throw new InvalidOperationException("The service stopped as it started.");
        };
        ITransactionStep[] steps = [new MakesFolder(Data), new StartServiceStep(service.Name, Data, "Starting it")];

        var outcome = await new TransactionRunner(Context(windows), Path.Combine(root, "journal.jsonl")).RunAsync(steps, "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        Directory.Exists(Data).Should().BeFalse();
        outcome.Failure!.Message.Should().Be("The service stopped as it started. Its log says: The Price API stopped: System.IO.IOException: address already in use");
    }

    private void Write(params string[] lines)
    {
        Directory.CreateDirectory(ServiceLog.FolderIn(Data));
        File.WriteAllLines(LogFile, lines);
    }

    private static string Line(DateTimeOffset at, string level, string text) =>
        $"{at.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture)} [{level}] {text}";

    private sealed class MakesFolder(string folder) : ITransactionStep
    {
        public string Title => "Its folder";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
            Task.FromResult(StepChanges.UndoneBy(FolderSnapshot.Take(context, folder)));

        public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            Directory.CreateDirectory(folder);
            return Task.CompletedTask;
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
