using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup.Tests.Servers;

/// <summary>
/// Who puts the shop's database back (docs/adr/0026): on a first install the set-up's undo alone, as postgres; the server's own
/// role is refused while an autovacuum worker is in the database.
/// </summary>
public class CopyServerDatabaseStepTests
{
    private static readonly PostgresTarget ServerRole = new("bin", 5432, "scheduleapp", "pgpass.conf");

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    [Test]
    public async Task A_first_install_leaves_dropping_its_new_database_to_the_set_up_and_copies_nothing()
    {
        var postgres = new FakePostgres(databaseThere: false);
        var context = Context(postgres);
        var step = new CopyServerDatabaseStep(ServerRole, "scheduleapp", setsUpServer: true, "Copying");

        var changes = await step.CaptureAsync(context, Cancellation);
        await step.RunAsync(context, null, Cancellation);

        changes.Undo.Should().BeEmpty();
        changes.Commit.Should().BeEmpty();
        postgres.Ran.Should().OnlyContain(sql => sql.StartsWith("SELECT"));
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_database_thats_there_is_copied_aside_and_put_back_from_its_copy(bool setsUpServer)
    {
        var step = new CopyServerDatabaseStep(ServerRole, "scheduleapp", setsUpServer, "Copying");

        var changes = await step.CaptureAsync(Context(new FakePostgres(databaseThere: true)), Cancellation);

        changes.Undo.Should().ContainSingle().Which.Should().BeOfType<RestoreDatabaseCopyUndo>().Which.Database.Should().Be("scheduleapp");
        changes.Commit.Should().ContainSingle().Which.Should().BeOfType<DropDatabaseCommit>();
    }

    [Test]
    public async Task An_update_that_finds_no_database_drops_the_one_it_makes()
    {
        var step = new CopyServerDatabaseStep(ServerRole, "scheduleapp", setsUpServer: false, "Copying");

        var changes = await step.CaptureAsync(Context(new FakePostgres(databaseThere: false)), Cancellation);

        changes.Undo.Should().ContainSingle().Which.Should().Be(new DropDatabaseUndo(ServerRole, "scheduleapp", Existed: false));
    }

    private static TransactionContext Context(FakePostgres postgres) =>
        new(Path.GetTempPath()) { RetryDelays = [], Windows = WindowsPorts.Real with { Programs = postgres } };

    private sealed class FakePostgres(bool databaseThere) : IProgramRunner
    {
        public List<string> Ran { get; } = [];

        public Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
            IProgress<string>? lines, CancellationToken ct)
        {
            Ran.Add(arguments[^1]);
            return Task.FromResult(new ProgramResult(0, databaseThere ? "1" : "0", ""));
        }
    }
}
