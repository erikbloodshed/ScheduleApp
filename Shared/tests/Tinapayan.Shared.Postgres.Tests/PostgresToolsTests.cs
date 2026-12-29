using AwesomeAssertions;
using Npgsql;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>
/// PostgresTools running PostgreSQL's own tools as the backups do, with no server: one that fails throws what it wrote, a
/// cancelled run throws, and where the tools are looked for. A run that succeeds, can't wait at a prompt and is stopped in
/// time needs a database, so each app's DatabaseBackupsTests have those.
/// </summary>
public sealed class PostgresToolsTests
{
    private static readonly NpgsqlConnectionStringBuilder Connection = new("Host=localhost;Username=bakeshop");

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    [Test]
    public async Task A_tool_that_fails_throws_what_it_wrote()
    {
        var notABackup = Path.Combine(Path.GetTempPath(), $"not a backup {Guid.NewGuid():N}.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        try
        {
            var list = () => new PostgresTools("Bakeshop backups", null).RunAsync("pg_restore", Connection, ["--list", notABackup], Cancellation);

            (await list.Should().ThrowAsync<PostgresToolException>())
                .Which.Error.Should().Contain("does not appear to be a valid archive");
        }
        finally
        {
            File.Delete(notABackup);
        }
    }

    [Test]
    public async Task A_cancelled_run_throws()
    {
        var run = () => new PostgresTools("Bakeshop backups", null).RunAsync("pg_dump", Connection, ["--version"], new CancellationToken(canceled: true));

        await run.Should().ThrowAsync<OperationCanceledException>();
    }

    // An app whose settings aren't in appsettings.json has its own file named.
    [Test]
    public void Tools_not_found_are_said_to_be_set_in_the_apps_own_settings_file()
    {
        new PostgresTools("Bakeshop backups", null).NotFoundText.Should().Contain("in appsettings.json");
        new PostgresTools("Bakeshop backups", null, settingsFile: "server.json").NotFoundText.Should().Contain("in server.json");
    }

    // Backups:ToolsFolder, for tools somewhere the search doesn't look.
    [Test]
    public void The_folder_set_in_the_settings_is_looked_in_first_and_the_path_last()
    {
        var configured = Path.Combine(Path.GetTempPath(), "Tools", "PostgreSQL");

        var folders = PostgresTools.CandidateFolders(configured).ToList();

        folders[0].Should().Be(configured);
        var path = Environment.GetEnvironmentVariable("PATH")!.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        folders.TakeLast(path.Length).Should().Equal(path);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public void A_blank_folder_counts_as_none_set(string configured) =>
        PostgresTools.CandidateFolders(configured).Should().Equal(PostgresTools.CandidateFolders(null));

    // A folder set that has no tools in it, such as one left over from an old install, isn't the end of it.
    [Test]
    public async Task A_folder_set_without_the_tools_falls_back_on_the_search()
    {
        var empty = Directory.CreateTempSubdirectory("no-postgres-tools-").FullName;
        var notABackup = Path.Combine(empty, "not a backup.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        try
        {
            var list = () => new PostgresTools("Bakeshop backups", empty).RunAsync("pg_restore", Connection, ["--list", notABackup], Cancellation);

            (await list.Should().ThrowAsync<PostgresToolException>("it ran the installed pg_restore, on a file that isn't a backup"))
                .Which.Error.Should().Contain("does not appear to be a valid archive");
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }
}
