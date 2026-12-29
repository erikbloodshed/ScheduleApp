using AwesomeAssertions;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>
/// PostgreSQL's password file as the app reads and writes it: a connection's password is the first matching line's, * for
/// any, : and \ escaped; keeping one puts its line first, in place of the user's own for the same server, every other line
/// kept as it was.
/// </summary>
public class PasswordFileTests
{
    [Test]
    public void The_first_line_that_matches_gives_the_password_a_star_matching_anything()
    {
        string[] lines =
        [
            "# the shop's server",
            "",
            "localhost:5432:bakery:bakeshop:bakery only",
            "otherhost:*:*:bakeshop:elsewhere",
            "localhost:*:*:bakeshop:any port",
            "localhost:5432:*:bakeshop:too late",
        ];

        PasswordFile.Find(lines, "localhost", 5432, "postgres", "bakeshop").Should().Be("any port");
        PasswordFile.Find(lines, "localhost", 5432, "bakery", "bakeshop").Should().Be("bakery only");
        PasswordFile.Find(lines, "localhost", 5432, "postgres", "postgres").Should().BeNull();
    }

    [Test]
    public void An_escaped_colon_or_backslash_is_part_of_its_field()
    {
        string[] lines = [@"localhost:5432:*:bakeshop:pan\:de\\sal"];

        PasswordFile.Find(lines, "localhost", 5432, "postgres", "bakeshop").Should().Be(@"pan:de\sal");
        PasswordFile.Escape(@"pan:de\sal").Should().Be(@"pan\:de\\sal");
    }

    [Test]
    public void A_password_kept_goes_first_in_place_of_the_users_own_line_and_every_other_line_stays()
    {
        string[] lines =
        [
            "# kept",
            "localhost:5432:bakery:bakeshop:bakery only",
            "localhost:5432:*:bakeshop:old",
            "localhost:5432:*:bakeshop_reader:reader",
        ];

        PasswordFile.WithPassword(lines, "localhost", 5432, "bakeshop", "new:one").Should().Equal(
            @"localhost:5432:*:bakeshop:new\:one",
            "# kept",
            "localhost:5432:bakery:bakeshop:bakery only",
            "localhost:5432:*:bakeshop_reader:reader");
    }

    [Test]
    public void Keeping_a_password_makes_the_file_and_its_folder_and_it_reads_back()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bakeshop-password-file-tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(folder, "postgresql", "pgpass.conf");
        try
        {
            PasswordFile.Keep(path, "localhost", 5432, "bakeshop", "first");
            PasswordFile.Keep(path, "localhost", 5432, "bakeshop", "second");

            File.ReadAllLines(path).Should().Equal("localhost:5432:*:bakeshop:second");
            PasswordFile.Find(path, "localhost", 5432, "postgres", "bakeshop").Should().Be("second");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public void A_file_that_isnt_there_has_no_password()
    {
        PasswordFile.Find(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "pgpass.conf"), "localhost", 5432, "postgres", "bakeshop")
            .Should().BeNull();
    }
}