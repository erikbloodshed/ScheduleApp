using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>How an app's --update-database ends, which setup reads. What it does to a database is in the app's own tests.</summary>
public sealed class DatabaseUpdateCommandTests
{
    private static readonly BackupWords Words = new("Bakeshop");

    [Test]
    public void Only_the_apps_own_refusals_end_as_refused_any_other_rule_that_stops_it_is_a_failure()
    {
        var oldest = new OldestUpdatable("02_Packs", "That backup is too old.", "The database is too old.");
        var refusals = DatabaseUpdateCommand.RefusalsOf(Words, oldest);

        foreach (var refusal in new[] { Words.DatabaseFromLaterVersionText, Words.DatabaseNotThisAppsText, oldest.DatabaseText })
        {
            DatabaseUpdateCommand.ExitCodeFor(new BusinessRuleException(refusal), refusals).Should().Be(DatabaseUpdateCommand.Refused, refusal);
        }

        DatabaseUpdateCommand.ExitCodeFor(new BusinessRuleException(new PostgresTools("Bakeshop backups", null).NotFoundText), refusals).Should().Be(DatabaseUpdateCommand.Failed,
            "pg_dump not found is a PC to put right, not a database to leave alone");
        DatabaseUpdateCommand.ExitCodeFor(new TimeoutException(), refusals).Should().Be(DatabaseUpdateCommand.Failed);
        DatabaseUpdateCommand.ExitCodeFor(new DatabaseUpdateCommand.LeftToTheAppException(), refusals).Should().Be(DatabaseUpdateCommand.LeftToTheApp);
    }

    [Test]
    public void An_app_with_no_oldest_update_refuses_only_another_apps_database_and_a_later_versions() =>
        DatabaseUpdateCommand.RefusalsOf(Words, oldest: null).Should().BeEquivalentTo(Words.DatabaseFromLaterVersionText, Words.DatabaseNotThisAppsText);
}
