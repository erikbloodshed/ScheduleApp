using System.Text;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// The postgres password kept on the PC for its administrators alone (the repository's docs/adr/0003): its own pgpass.conf in
/// %ProgramData%\Tinapayan\Postgres, and PostgresPasswordKept in HKLM, one place for the shop's apps, so no setup on the PC
/// asks for it again. Setups from before this one kept it in a place of their app's own, which is read where this one
/// hasn't it, and left there.
/// </summary>
public static class KeptPassword
{
    /// <summary>The folder in ProgramData and the key in HKLM\Software, the shop's and no one app's.</summary>
    public const string Place = "Tinapayan";

    public static string Folder => FolderOf(Place);

    public static string RegistryKey => KeyOf(Place);

    /// <summary>The file it's read from: the one a setup kept it in, or, before any has, the one it will be.</summary>
    public static string FileFor(AppDescription app) => FileOf(KeptPlace(app) ?? Place);

    /// <summary>The file setup keeps it in from now on: the one a typed password is written to.</summary>
    public static string NewFile => FileOf(Place);

    public static bool IsKept(AppDescription app) => KeptPlace(app) is not null;

    /// <summary>
    /// This PC as it was read, the password kept on it tried: one PostgreSQL refuses (changed since, in pgAdmin say, or
    /// kept by another app's setup for a PostgreSQL installed again) counts as not kept, so setup asks for the right one
    /// rather than failing on it, run after run.
    /// </summary>
    public static async Task<Machine> TriedAsync(Machine machine, AppDescription app, IPostgresPasswordCheck postgres, CancellationToken ct) =>
        machine is { PostgresInstalled: true, PostgresPasswordKept: true }
        && PgPassRules.PasswordOf(File.ReadAllLines(FileFor(app)), "localhost", PostgresPortRules.Default, "postgres", "postgres") is { } kept
            ? await TriedAsync(machine, kept, postgres, ct).ConfigureAwait(false)
            : machine;

    internal static async Task<Machine> TriedAsync(Machine machine, string kept, IPostgresPasswordCheck postgres, CancellationToken ct) =>
        (await postgres.CheckAsync(machine.PostgresFolder, kept, ct).ConfigureAwait(false)).Refused ? machine with { PostgresPasswordKept = false } : machine;

    public static void Write(string password)
    {
        var shops = Path.GetDirectoryName(Folder)!;
        Folders.TakeOver(shops);
        Folders.Protect(shops, usersMayOpen: true);
        Folders.TakeOver(Folder);
        Folders.Protect(Folder);
        File.Delete(NewFile);
        File.WriteAllText(NewFile, PostgresInstallRules.KeptLine(password) + "\r\n", new UTF8Encoding(false));
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(RegistryKey, writable: true);
        key.SetValue(PostgresInstallRules.KeptValue, 1, Microsoft.Win32.RegistryValueKind.DWord);
    }

    private static string? KeptPlace(AppDescription app)
    {
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        foreach (var place in app.EarlierPasswordPlaces.Prepend(Place))
        {
            using var key = machine.OpenSubKey(KeyOf(place));
            if (key?.GetValue(PostgresInstallRules.KeptValue) is 1 or "1" && File.Exists(FileOf(place)))
            {
                return place;
            }
        }

        return null;
    }

    private static string KeyOf(string place) => $@"Software\{place}";

    private static string FolderOf(string place) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), place, "Postgres");

    private static string FileOf(string place) => Path.Combine(FolderOf(place), PostgresInstallRules.KeptFile);
}

/// <summary>A postgres password typed (PostgreSQL installed by someone else) kept before PostgreSQL is set up with it.</summary>
public sealed class KeepPostgresPasswordStep(string password, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(
        new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, KeptPassword.RegistryKey, RegistryPlaces.Key(RegistryRoot.LocalMachine, KeptPassword.RegistryKey)),
        FolderSnapshot.Take(context, KeptPassword.Folder)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        KeptPassword.Write(password);
        return Task.CompletedTask;
    }
}

/// <summary>The app's role and the Windows user's pgpass.conf holding its password, as the app reads them.</summary>
public static class AppRole
{
    /// <summary>
    /// The pgpass.conf of the Windows user setup sets PostgreSQL up for, the one signed in at the PC (<see cref="SignedInUser"/>),
    /// which the app, psql and pg_dump read as them.
    /// </summary>
    public static string UserPassFile => SignedInUser.PassFile;

    /// <summary>Whether the file holds a password for the role on this PC's PostgreSQL (5432).</summary>
    public static bool IsKnownIn(string role, string passFile) => PasswordIn(role, passFile) is not null;

    /// <summary>The role's password in the file, on this PC's PostgreSQL or another PC's (<paramref name="host"/>), or null when it holds none.</summary>
    public static string? PasswordIn(string role, string passFile, string host = PostgresTarget.ThisPc) =>
        File.Exists(passFile) ? PgPassRules.PasswordOf(File.ReadAllLines(passFile), host, PostgresPortRules.Default, "postgres", role) : null;

    /// <summary>
    /// The role's line put first in the file, in place of any for it on <paramref name="host"/>'s port, the others kept as they are after
    /// it: libpq takes the first line that matches, so an older one for any host, port or role (*:*:*:the app's role:old)
    /// never wins over the password just set.
    /// </summary>
    public static void WriteLine(string role, string passFile, string password, string host = PostgresTarget.ThisPc)
    {
        var port = PostgresPortRules.Default.ToString(System.Globalization.CultureInfo.InvariantCulture);
        List<string> kept = [PgPassRules.Line(host, port, "*", role, password)];
        if (File.Exists(passFile))
        {
            kept.AddRange(File.ReadAllLines(passFile).Where(line => !line.StartsWith($"{PgPassRules.Field(host)}:{port}:*:{role}:", StringComparison.Ordinal)));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(passFile)!);
        File.WriteAllText(passFile, string.Join("\r\n", kept) + "\r\n", new UTF8Encoding(false));
    }
}

/// <summary>
/// PostgreSQL set up for the app, as the Windows user installing (the repository's docs/adr/0003), as Setup-Database.ps1 does it by hand:
/// the app's role made as postgres (LOGIN, CREATEDB: a restore and a backup's weekly proof make databases of their
/// own) with a new password, put in the user's own pgpass.conf. A role there already, made for another Windows user,
/// keeps the password every other user's file holds: setup leaves it, and the update, to the app as it opens. Undone by
/// dropping the role it made and putting the user's pgpass.conf back.
/// </summary>
public sealed class SetUpDatabaseStep(string role, PostgresTarget superuser, string userPassFile, string title) : ITransactionStep
{
    private bool roleExisted;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        roleExisted = await Psql.RunAsync(context, superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{role}'", ct).ConfigureAwait(false) == "1";
        return StepChanges.UndoneBy(
            new DeleteEmptyFolderUndo(Path.GetDirectoryName(userPassFile)!),
            FileBefore.Capture(context, userPassFile),
            new RestoreRoleUndo(superuser, role, roleExisted, VerifierCopy: null));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (!roleExisted)
        {
            var password = PasswordGenerator.New();
            await Psql.RunSecretAsync(context, superuser, $"CREATE ROLE \"{role}\" LOGIN CREATEDB PASSWORD '{password}';", ct).ConfigureAwait(false);
            context.Faults.At("role made");
            AppRole.WriteLine(role, userPassFile, password);
            context.Faults.At("password kept");
        }
        else if (!AppRole.IsKnownIn(role, userPassFile))
        {
            detail?.Report($"{role} is there already, with another Windows user's password: the app asks for it as it opens");
            return;
        }

        // Signed in as the role with the user's own file, as the app will.
        await Psql.RunAsync(context, superuser with { Role = role, PassFile = userPassFile }, "SELECT 1", ct).ConfigureAwait(false);
    }
}

/// <summary>A role setup made, dropped again; one whose password setup reset, given its old one back (kept in the rollback folder).</summary>
public sealed record RestoreRoleUndo(PostgresTarget Superuser, string Role, bool Existed, string? VerifierCopy) : UndoAction
{
    public override string Describe() => Existed ? $"Gave the role {Role} back its password" : $"Dropped the role {Role}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Existed)
        {
            await Psql.RunAsync(context, Superuser, $"DROP ROLE IF EXISTS \"{Psql.Name(Role)}\"", ct).ConfigureAwait(false);
        }
        else if (VerifierCopy is not null && File.Exists(VerifierCopy) && (await File.ReadAllTextAsync(VerifierCopy, ct).ConfigureAwait(false)).Trim() is { Length: > 0 } verifier
                 && !verifier.Contains('\'', StringComparison.Ordinal))
        {
            await Psql.RunSecretAsync(context, Superuser, $"ALTER ROLE \"{Psql.Name(Role)}\" PASSWORD '{verifier}';", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// A step on the database as the app's role, run only where the Windows user installing has the role's password: one
/// whose role another Windows user's setup made leaves the database to the app as it opens for them (the repository's docs/adr/0003),
/// and says so. Asked as it's captured, after an earlier step may have put the password in the user's file.
/// </summary>
public sealed class AsAppRoleStep(ITransactionStep step, string role, string userPassFile) : ITransactionStep
{
    private bool skipped;

    public string Title => step.Title;

    /// <summary>The step it runs as the app's role.</summary>
    public ITransactionStep Step => step;

    /// <summary>Whether it was left to the app, the user installing having no password for the role.</summary>
    public bool Skipped => skipped;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        skipped = !AppRole.IsKnownIn(role, userPassFile);
        return skipped ? Task.FromResult(StepChanges.None) : step.CaptureAsync(context, ct);
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (skipped)
        {
            detail?.Report($"left to the app as it opens: this Windows user has no password for {role}");
            return Task.CompletedTask;
        }

        return step.RunAsync(context, detail, ct);
    }
}

/// <summary>
/// The shop's database brought up to the new version by the new app (the app --update-database,
/// the repository's docs/adr/0003), before the app's API starts: a restore cut short put back, a Before update backup, then the updates,
/// each said as it's done; a database that isn't there made. It runs as the Windows user installing, with the role's
/// password from their own pgpass.conf, on the database the install names (ConnectionStrings__Default, over the staged
/// app's own, which has no installation.ini yet). Where the backups folder is another Windows user's, the app leaves the
/// update to itself as it opens for them. Given the database the app had to itself (<paramref name="moveFrom"/>), it moves
/// the data in from there first, where its section holds none (the repository's docs/adr/0004). Undone by the copy of the
/// database, or of its section, and by letting the one it moved from be written to again.
/// </summary>
public sealed class UpdateDatabaseStep(AppDescription app, string staged, PostgresTarget appRole, string database, string? moveFrom, string title) : ITransactionStep
{
    /// <summary>The app's exit codes for --update-database (DatabaseUpdateCommand).</summary>
    public const int Done = 0, Refused = 1, LeftToTheApp = 3;

    public string Title => title;

    /// <summary>Whether the app left the update to itself as it next opens (the backups folder another Windows user's).</summary>
    public bool LeftToApp { get; private set; }

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        ReopenDatabaseUndo.OfMoveAsync(context, appRole, moveFrom, ct);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var settings = new Dictionary<string, string>
        {
            ["ConnectionStrings__Default"] = $"Host=localhost;Database={Psql.Name(database)};Username={app.Role}",
            ["PGPASSFILE"] = appRole.PassFile,
        };
        if (moveFrom is not null)
        {
            settings["Database__MoveFrom"] = Psql.Name(moveFrom);
        }

        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, app.Exe), ["--update-database"], settings, detail, ct).ConfigureAwait(false);
        switch (update.ExitCode)
        {
            case Done:
                return;
            case LeftToTheApp:
                LeftToApp = true;
                return;
            case Refused:
                throw new InvalidOperationException($"The new version won't update {database}: {update.Said}");
            default:
                throw new InvalidOperationException(update.Said.Length > 0 ? update.Said : $"The app's update ended with {update.ExitCode}.");
        }
    }
}
