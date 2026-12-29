using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>The installation.ini setup writes beside an app and its API, read from a folder of the test's own.</summary>
public sealed class InstallationSettingsTests
{
    private const string AppConnection = "Host=localhost;Database=bakeshop;Username=bakeshop";

    [Test]
    public async Task The_database_setup_named_goes_over_appsettings_and_nothing_else_does()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));

        connection.Database.Should().Be("tinapayan_shop");
        connection.Host.Should().Be("localhost");
        connection.Username.Should().Be("bakeshop");
    }

    [Test]
    public void With_no_file_it_is_appsettings_database_as_a_copy_built_from_source_has_it()
    {
        using var folder = new ScratchFolder();

        Read(folder.Path).GetConnectionString("Default").Should().Be(AppConnection);
    }

    [Test]
    public async Task A_blank_name_leaves_appsettings_database()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=\r\n");

        Read(folder.Path).GetConnectionString("Default").Should().Be(AppConnection);
    }

    [Test]
    public async Task What_comes_after_it_still_outranks_it()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder.Path)
            .AddInMemoryCollection([new("ConnectionStrings:Default", "Host=localhost;Database=a_copy;Username=bakeshop")])
            .Build();

        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")).Database
            .Should().Be("a_copy", "the app's ConnectionStrings__Default, as a check on a copy of the data sets it, comes after");
    }

    [Test]
    public void A_name_is_quoted_as_a_connection_string_needs_it()
    {
        new NpgsqlConnectionStringBuilder(InstallationSettings.WithDatabase(AppConnection, " shop;data ")).Database
            .Should().Be("shop;data");
    }

    [Test]
    public async Task The_database_to_move_the_data_from_is_for_the_installed_one_alone()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan\r\nMoveFrom=bakeshop\r\n");

        InstallationSettings.MoveFromOf(Read(folder.Path)).Should().Be("bakeshop");
        InstallationSettings.MoveFromOf(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
                .AddInstallationSettings(folder.Path)
                .AddInMemoryCollection([new("ConnectionStrings:Default", "Host=localhost;Database=a_copy;Username=bakeshop")])
                .Build())
            .Should().BeNull("a check on a copy of the data takes nothing in");
        InstallationSettings.MoveFromOf(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection), new(InstallationSettings.MoveFromKey, "bakeshop_old")])
                .Build())
            .Should().Be("bakeshop_old", "setup gives it to --update-database itself");
    }

    [Test]
    public async Task The_database_on_another_PC_is_opened_there_encrypted()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan\r\nServer=office-pc\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));
        (connection.Host, connection.Database, connection.Username).Should().Be(("office-pc", "tinapayan", "bakeshop"));
        (connection.SslMode, connection.ChannelBinding).Should().Be((SslMode.Require, ChannelBinding.Require));
    }

    [Test]
    public async Task A_PC_with_no_name_in_the_file_opens_appsettings_database_on_the_server_it_names()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nServer=office-pc\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));

        (connection.Host, connection.Database).Should().Be(("office-pc", "bakeshop"), "as an MSI from before setup could leave it");
    }

    private static IConfiguration Read(string folder) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder)
            .Build();

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("installation-settings-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
