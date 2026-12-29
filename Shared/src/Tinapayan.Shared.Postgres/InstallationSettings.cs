using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// What setup set for this PC, in an installation.ini it writes beside the app and beside its API (StepFactory's
/// InstallationIni): the database's name and, on a PC that opens another's, the PC it's on (docs/adr/0005). Both go over
/// appsettings.json's. A copy built from source has no such file, so the developer's and the tests' databases are
/// appsettings.json's. Added after appsettings.json and before anything that should outrank it: a database the Windows user
/// opened instead, where the app offers that, then the app's environment variables.
/// </summary>
public static class InstallationSettings
{
    /// <summary>The file's name, beside each installed program.</summary>
    public const string FileName = "installation.ini";

    /// <summary>The database's name: [Database] Name= in the file.</summary>
    public const string DatabaseNameKey = "Database:Name";

    /// <summary>The PC the database is on, by name or address: [Database] Server= in the file, with none when it's this one.</summary>
    public const string ServerKey = "Database:Server";

    /// <summary>
    /// The database the app had to itself before the shop's apps shared one: [Database] MoveFrom= in the file, whose data
    /// is moved into the app's section of the installed one where that holds none (docs/adr/0004). Setup
    /// gives it to --update-database in the environment too.
    /// </summary>
    public const string MoveFromKey = "Database:MoveFrom";

    /// <summary>The database the file's <see cref="MoveFromKey"/> is for: the one it names.</summary>
    private const string MoveToKey = "Database:MoveTo";

    /// <summary>
    /// Adds <see cref="FileName"/> in <paramref name="folder"/>, when it's there, and puts the database name and
    /// the server it holds into ConnectionStrings:Default, the rest of that connection string as it was.
    /// </summary>
    public static IConfigurationBuilder AddInstallationSettings(this IConfigurationBuilder config, string folder)
    {
        var path = Path.Combine(folder, FileName);
        config.AddDatabaseName(path);
        var file = new ConfigurationBuilder().AddIniFile(path, optional: true, reloadOnChange: false).Build();
        if (file[ServerKey] is { } server && !string.IsNullOrWhiteSpace(server))
        {
            config.AddInMemoryCollection([new("ConnectionStrings:Default", ServerConnections.On(ConnectionStringOf(config.Build()), server))]);
        }

        if (file[MoveFromKey] is { Length: > 0 } from)
        {
            config.AddInMemoryCollection([new(MoveFromKey, from), new(MoveToKey, DatabaseOf(config.Build()))]);
        }

        return config;
    }

    /// <summary>
    /// The database to move the data from (<see cref="MoveFromKey"/>), or null: only into the one the installation names,
    /// never one a Windows user opened instead, or a check's scratch copy.
    /// </summary>
    public static string? MoveFromOf(IConfiguration settings) =>
        settings[MoveFromKey] is { Length: > 0 } from && (settings[MoveToKey] is not { } to || to == DatabaseOf(settings)) ? from : null;

    /// <summary>The database ConnectionStrings:Default names.</summary>
    public static string DatabaseOf(IConfiguration settings) =>
        new NpgsqlConnectionStringBuilder(ConnectionStringOf(settings)).Database ?? string.Empty;

    private static string ConnectionStringOf(IConfiguration settings) =>
        settings.GetConnectionString("Default") ?? throw new InvalidOperationException("Missing 'ConnectionStrings:Default' configuration value.");

    /// <summary><paramref name="connectionString"/> to the database <paramref name="name"/>, quoted as Npgsql needs it.</summary>
    public static string WithDatabase(string connectionString, string name) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = name.Trim() }.ConnectionString;

    /// <summary>
    /// The [Database] Name= in the .ini at <paramref name="path"/>, when it's there and not blank, put into
    /// ConnectionStrings:Default. Read from that file alone, so a later file with no name leaves an earlier one's.
    /// </summary>
    public static IConfigurationBuilder AddDatabaseName(this IConfigurationBuilder config, string path)
    {
        var name = File.Exists(path)
            ? new ConfigurationBuilder().AddIniFile(path, optional: true, reloadOnChange: false).Build()[DatabaseNameKey]
            : null;
        if (!string.IsNullOrWhiteSpace(name))
        {
            config.AddInMemoryCollection([new("ConnectionStrings:Default", WithDatabase(ConnectionStringOf(config.Build()), name))]);
        }

        return config;
    }
}
