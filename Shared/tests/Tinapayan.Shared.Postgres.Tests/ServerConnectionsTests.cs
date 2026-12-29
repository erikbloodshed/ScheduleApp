using AwesomeAssertions;
using Npgsql;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>An app's connection to the PC that holds the shop's database (docs/adr/0005), and PostgreSQL's tools' the same.</summary>
public sealed class ServerConnectionsTests
{
    private const string Installed = "Host=localhost;Database=tinapayan;Username=bakeshop";

    [Test]
    public void Another_PCs_server_is_only_reached_encrypted_and_by_its_tools_too()
    {
        var connection = new NpgsqlConnectionStringBuilder(ServerConnections.On(Installed, " office-pc "));

        (connection.Host, connection.Database, connection.Username).Should().Be(("office-pc", "tinapayan", "bakeshop"));
        (connection.SslMode, connection.ChannelBinding).Should().Be((SslMode.Require, ChannelBinding.Require));
        ServerConnections.OtherPcOf(connection).Should().Be("office-pc");
        ToolsEnvironment(connection).Should().Contain("PGHOST", "office-pc").And.Contain("PGSSLMODE", "require").And.Contain("PGCHANNELBINDING", "require");
    }

    [Test]
    [Arguments("localhost")]
    [Arguments("127.0.0.1")]
    [Arguments("::1")]
    public void This_PCs_server_is_reached_as_it_was(string server)
    {
        var connection = new NpgsqlConnectionStringBuilder(ServerConnections.On(Installed, server));

        (connection.Host, connection.SslMode, connection.ChannelBinding).Should().Be((server, SslMode.Prefer, ChannelBinding.Prefer));
        ServerConnections.OtherPcOf(connection).Should().BeNull();
        ToolsEnvironment(connection).Should().NotContainKeys("PGSSLMODE", "PGCHANNELBINDING");
    }

    [Test]
    public void This_PCs_own_name_is_this_PC()
    {
        ServerConnections.OtherPcOf(new NpgsqlConnectionStringBuilder(Installed) { Host = Environment.MachineName.ToLowerInvariant() }).Should().BeNull();
    }

    private static Dictionary<string, string?> ToolsEnvironment(NpgsqlConnectionStringBuilder connection)
    {
        var environment = new Dictionary<string, string?>();
        new PostgresTools("Bakeshop backups", null).SetConnection(environment, connection);
        return environment;
    }
}
