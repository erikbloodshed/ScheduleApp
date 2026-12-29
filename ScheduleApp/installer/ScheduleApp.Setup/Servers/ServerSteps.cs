using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace ScheduleApp.Setup.Servers;

/// <summary>
/// ScheduleApp Server set up in PostgreSQL (docs/plan/server.md): its role and
/// the role's password in the service's own pgpass.conf (Setup-Database.ps1, the postgres password read from where it's
/// kept), its settings (server.json), its data folder kept for itself and administrators, its certificate, and the values
/// in HKLM that say it's set up. Undone by dropping the database and the role it made (or giving
/// the role back its old password), and putting the folder and registry back as they were.
/// </summary>
public sealed class SetUpServerStep(InstallIdentity identity, string database, int clockPort, string staged, string postgresBin, string title) : ITransactionStep
{
    public string Title => title;

    private string Role => identity.ServerRole;

    private PostgresTarget Superuser => new(postgresBin, PostgresPortRules.Default, "postgres", KeptPassword.FileFor(identity.App));

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var roleExisted = await Psql.RunAsync(context, Superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{Role}'", ct).ConfigureAwait(false) == "1";
        string? verifier = null;
        if (roleExisted)
        {
            verifier = context.NewCopyPath("role-verifier");
            await File.WriteAllTextAsync(verifier, await Psql.RunAsync(context, Superuser, $"SELECT rolpassword FROM pg_authid WHERE rolname = '{Role}'", ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }

        var databaseExisted = await Psql.DatabaseExistsAsync(context, Superuser, database, ct).ConfigureAwait(false);
        return StepChanges.UndoneBy(
            new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, identity.RegistryKey, RegistryPlaces.Key(RegistryRoot.LocalMachine, identity.RegistryKey)),
            FolderSnapshot.Take(context, identity.ServiceDataFolder),
            new RestoreRoleUndo(Superuser, Role, roleExisted, verifier),
            new DropDatabaseUndo(Superuser, database, databaseExisted));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var programs = context.Windows.Programs;
        Folders.Protect(identity.ServiceDataFolder, service: identity.ServiceName);
        var passFile = Path.Combine(identity.ServiceDataFolder, "pgpass.conf");
        var made = await programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(staged, "Scripts", "Setup-Database.ps1"),
                "-Role", Role, "-Port", PostgresPortRules.Default.ToString(CultureInfo.InvariantCulture), "-PgPassFile", passFile,
                "-PostgresBin", postgresBin, "-PostgresPassFile", KeptPassword.FileFor(identity.App), "-NonInteractive", "-ResetUnknownRolePassword"],
            null, detail, ct).ConfigureAwait(false);
        if (made.ExitCode != 0)
        {
            throw new InvalidOperationException($"ScheduleApp Server couldn't be given its role in PostgreSQL: {made.Said}");
        }

        context.Faults.At("server role");
        await File.WriteAllTextAsync(Path.Combine(identity.ServiceDataFolder, "server.json"), ServerSettings.Json(identity, database, clockPort), new UTF8Encoding(false), ct).ConfigureAwait(false);
        var certificate = await programs.RunAsync(Path.Combine(staged, "Server", "ScheduleApp.Server.exe"),
            ["--fingerprint", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, null, ct).ConfigureAwait(false);
        if (certificate.ExitCode != 0)
        {
            throw new InvalidOperationException($"ScheduleApp Server couldn't make its certificate: {certificate.Said}");
        }

        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(identity.RegistryKey, writable: true);
        key.SetValue("ServerCertificateFingerprint", certificate.Output.Trim());
        key.SetValue("ServerConfigured", 1, Microsoft.Win32.RegistryValueKind.DWord);
    }
}

/// <summary>
/// The folder ScheduleApp Server keeps its backups in, for its service, SYSTEM and Administrators alone: each is the whole database,
/// which no other Windows user of this PC may read, nor add one for an administrator to put back. Done by every install,
/// update and repair, as the folder an older one left may let them. Undone by giving it back the protection it had.
/// </summary>
public sealed class KeepBackupsStep(string folder, string service, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new RestoreFolderProtectionUndo(folder, Folders.Sddl(folder))));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        Folders.Protect(folder, service: service);
        return Task.CompletedTask;
    }
}

/// <summary>
/// ScheduleApp Server's settings in its data folder (server.json): its database and role, reached on PostgreSQL's own port,
/// which the connection doesn't name; the punch clocks' port; a test copy's own port too.
/// </summary>
public static class ServerSettings
{
    // As ScheduleApp Server itself reads them: a comment or a last comma left by a hand doesn't stop it, nor a name's case.
    private static readonly JsonDocumentOptions AsTheServerReads = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly JsonNodeOptions AnyCase = new() { PropertyNameCaseInsensitive = true };

    /// <summary>The settings file of the install's server.</summary>
    public static string PathOf(InstallIdentity identity) => Path.Combine(identity.ServiceDataFolder, "server.json");

    /// <summary>
    /// What the server here is set up on, or nothing where there's none, or this Windows user can't read its settings.
    /// Settings that can't be read count as none, for an uninstall; anything else setup does stops at <see cref="Problem"/>.
    /// </summary>
    public static (string? Database, int ClockPort) In(InstallIdentity identity)
    {
        try
        {
            return In(File.ReadAllText(PathOf(identity)));
        }
        catch (Exception unread) when (IsUnreadable(unread))
        {
            return (null, 0);
        }
    }

    /// <summary>Why the server's settings here can't be used, or null: taken for none, its clocks' port would be lost.</summary>
    public static string? Problem(InstallIdentity identity)
    {
        try
        {
            if (File.Exists(PathOf(identity)))
            {
                _ = In(File.ReadAllText(PathOf(identity)));
            }

            return null;
        }
        catch (Exception unread) when (IsUnreadable(unread))
        {
            return $"ScheduleApp Server's settings, {PathOf(identity)}, can't be read: {unread.Message} Put them right, then run setup again.";
        }
    }

    /// <summary>The database <paramref name="json"/>'s connection names, if any, and the punch clocks' port, 0 for none.</summary>
    public static (string? Database, int ClockPort) In(string json)
    {
        var settings = Read(json);
        var database = Section(settings, "ConnectionStrings")?["Default"]?.ToString().Split(';').Select(part => part.Split('=', 2))
            .FirstOrDefault(part => part.Length == 2 && part[0].Trim().Equals("Database", StringComparison.OrdinalIgnoreCase))?[1].Trim();
        var port = Section(settings, "PunchClocks")?["Port"]?.ToString();
        return (database, int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var clocks) ? clocks : 0);
    }

    /// <summary><paramref name="current"/> with the punch clocks' port in it, everything else in it kept.</summary>
    public static string WithClockPort(string current, int port)
    {
        var settings = Read(current);
        if (Section(settings, "PunchClocks") is { } clocks)
        {
            clocks["Port"] = port;
        }
        else
        {
            settings["PunchClocks"] = new JsonObject(AnyCase) { ["Port"] = port };
        }

        return Written(json => settings.WriteTo(json));
    }

    public static string Json(InstallIdentity identity, string database, int clockPort) => Written(json =>
    {
        json.WriteStartObject();
        json.WriteStartObject("ConnectionStrings");
        json.WriteString("Default", $"Host=localhost;Database={database};Username={identity.ServerRole};Passfile={Path.Combine(identity.ServiceDataFolder, "pgpass.conf")}");
        json.WriteEndObject();
        json.WriteStartObject("Server");
        json.WriteString("DataFolder", identity.ServiceDataFolder);
        if (!identity.IsShop)
        {
            json.WriteStartObject("Discovery");
            json.WriteNumber("Port", identity.Port);
            json.WriteEndObject();
        }

        json.WriteEndObject();
        json.WriteStartObject("PunchClocks");
        json.WriteNumber("Port", clockPort);
        json.WriteEndObject();
        if (!identity.IsShop)
        {
            json.WriteStartObject("Kestrel");
            json.WriteStartObject("Endpoints");
            json.WriteStartObject("Https");
            json.WriteString("Url", $"https://*:{identity.Port.ToString(CultureInfo.InvariantCulture)}");
            json.WriteEndObject();
            json.WriteEndObject();
            json.WriteEndObject();
        }

        json.WriteEndObject();
    });

    private static JsonObject Read(string json) =>
        JsonNode.Parse(json, AnyCase, AsTheServerReads) as JsonObject ?? throw new JsonException("They aren't settings.");

    private static JsonObject? Section(JsonObject settings, string name) => settings[name] as JsonObject;

    private static bool IsUnreadable(Exception failure) => failure is IOException or UnauthorizedAccessException or JsonException;

    private static string Written(Action<Utf8JsonWriter> write)
    {
        using var written = new MemoryStream();
        using (var json = new Utf8JsonWriter(written, new JsonWriterOptions { Indented = true }))
        {
            write(json);
        }

        return Encoding.UTF8.GetString(written.ToArray());
    }
}

/// <summary>
/// The punch clocks' port in the settings of a server already set up, the rest of them kept; read as the server starts.
/// Undone by putting the file back.
/// </summary>
public sealed class ClockPortStep(InstallIdentity identity, int port, string title) : ITransactionStep
{
    private WriteFileStep? write;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var path = ServerSettings.PathOf(identity);
        var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        write = new WriteFileStep(path, new UTF8Encoding(false).GetBytes(ServerSettings.WithClockPort(json, port)), title);
        return await write.CaptureAsync(context, ct).ConfigureAwait(false);
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => write!.RunAsync(context, detail, ct);
}

/// <summary>
/// The shop's database copied aside, as <see cref="CopyDatabaseStep"/> does. Where there's none yet and this run sets the server
/// up, there's nothing to undo: <see cref="SetUpServerStep"/>'s undo drops what the update makes, as postgres. The server's own
/// role can't always: PostgreSQL refuses it while an autovacuum worker is in a database just filled.
/// </summary>
public sealed class CopyServerDatabaseStep(PostgresTarget serverRole, string database, bool setsUpServer, string title) : ITransactionStep
{
    private readonly CopyDatabaseStep copy = new(serverRole, database, title);

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        setsUpServer && !await Psql.DatabaseExistsAsync(context, serverRole, database, ct).ConfigureAwait(false)
            ? StepChanges.None
            : await copy.CaptureAsync(context, ct).ConfigureAwait(false);

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => copy.RunAsync(context, detail, ct);
}

/// <summary>
/// The shop's data brought up to the new version by the new ScheduleApp Server (--update-database), before its service
/// starts: the database made where there's none, or else a Before update backup, then the updates, said as they're done.
/// Nothing of its own to undo: the copy taken before it is put back.
/// </summary>
public sealed class UpdateServerDatabaseStep(InstallIdentity identity, string staged, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, "Server", "ScheduleApp.Server.exe"),
            ["--update-database", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, detail, ct).ConfigureAwait(false);
        if (update.ExitCode != 0)
        {
            throw new InvalidOperationException($"ScheduleApp Server couldn't bring the shop's data up to this version: {update.Said}");
        }
    }
}

/// <summary>
/// The last check before the install is kept: ScheduleApp Server answers /status with the new version, its service still running,
/// within two minutes. Nothing to undo: it changes nothing.
/// </summary>
public sealed class CheckServerStep(InstallIdentity identity, string version, string title) : ITransactionStep
{
    private static readonly TimeSpan WaitFor = TimeSpan.FromMinutes(2);

    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var address = ServerAddressRules.ForPc("localhost", identity.Port);
        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (true)
        {
            if (context.Windows.Services.State(identity.ServiceName) is ServiceState.Stopped or ServiceState.Missing)
            {
                throw new InvalidOperationException(ServiceLog.Explain("ScheduleApp Server stopped as it started.", identity.ServiceDataFolder, context));
            }

            var check = await ServerProbe.CheckAsync(address, null, ct).ConfigureAwait(false);
            if (check.Answered && check.Version == version)
            {
                context.Faults.At("server answered");
                return;
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new TimeoutException(check.Answered
                    ? $"ScheduleApp Server answers as {check.Version}, not {version}."
                    : ServiceLog.Explain($"ScheduleApp Server didn't answer at {address} within {WaitFor.TotalMinutes:0} minutes: {check.Problem}", identity.ServiceDataFolder, context));
            }

            detail?.Report(check.Answered ? $"it answers as {check.Version}" : "waiting for it to answer");
            await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
    }
}
