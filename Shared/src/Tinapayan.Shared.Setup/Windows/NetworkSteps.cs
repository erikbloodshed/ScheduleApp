using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>What opening this PC's PostgreSQL to the shop's other PCs works on.</summary>
/// <param name="Superuser">postgres, on this PC.</param>
/// <param name="Role">The app's role, the one let in.</param>
/// <param name="Service">PostgreSQL's Windows service, started again where it listens to this PC alone.</param>
/// <param name="Firewall">The Windows Firewall rule for PostgreSQL's port, one for all the apps let in.</param>
/// <param name="EarlierFirewall">The app's own, which its script made before setup did this: it goes, whichever way.</param>
public sealed record NetworkAccess(PostgresTarget Superuser, string Role, string Service, FirewallRule Firewall, FirewallRule EarlierFirewall)
{
    /// <summary>The certificate and key setup makes for PostgreSQL's encryption, in its data folder.</summary>
    internal const string Certificate = "tinapayan.crt", Key = "tinapayan.key";

    internal async Task<IReadOnlyList<UndoAction>> EarlierRuleUndoAsync(TransactionContext context, CancellationToken ct) =>
        await context.Windows.Firewall.ExistsAsync(EarlierFirewall.Name, ct).ConfigureAwait(false) ? [new AddFirewallRuleUndo(EarlierFirewall)] : [];

    internal async Task RemoveEarlierRuleAsync(TransactionContext context, CancellationToken ct)
    {
        if (await context.Windows.Firewall.ExistsAsync(EarlierFirewall.Name, ct).ConfigureAwait(false))
        {
            await context.Windows.Firewall.RemoveAsync(EarlierFirewall.Name, ct).ConfigureAwait(false);
        }
    }

    internal async Task<string> AskAsync(TransactionContext context, string setting, CancellationToken ct) =>
        await Psql.RunAsync(context, Superuser, $"SHOW {setting}", ct).ConfigureAwait(false);

    /// <summary>PostgreSQL told to read its settings again, once it has (it does so on its own time), or what it won't take of them.</summary>
    internal async Task ReloadAsync(TransactionContext context, Func<Task<bool>> took, CancellationToken ct)
    {
        await Psql.RunAsync(context, Superuser, "SELECT pg_reload_conf()", ct).ConfigureAwait(false);
        for (var tries = 0; !await took().ConfigureAwait(false); tries++)
        {
            if (tries == 40)
            {
                var wrong = await Psql.RunAsync(context, Superuser,
                    "SELECT coalesce((SELECT string_agg('pg_hba.conf line ' || line_number || ': ' || error, '; ') FROM pg_hba_file_rules WHERE error IS NOT NULL), 'its log says why')", ct).ConfigureAwait(false);
                throw new InvalidOperationException($"PostgreSQL didn't take its new settings: {wrong}.");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The shop's other PCs let open the app's data in this PC's PostgreSQL (the repository's docs/adr/0005): encryption turned
/// on, with a certificate setup makes where PostgreSQL has none; lines of pg_hba.conf for the app's role alone, from the
/// PC's own subnets, encrypted, with its password; PostgreSQL listening to the network; and Windows Firewall's rule for its
/// port, from the local subnet, on private networks. Undone by putting PostgreSQL's files back, and having it read them.
/// </summary>
public sealed class LetOtherPcsInStep(NetworkAccess access, string title) : ITransactionStep
{
    // Read and written as Latin-1, so whatever its comments are written in stays as it is.
    private string hbaFile = "";
    private string dataFolder = "";
    private bool restarts;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        hbaFile = await access.AskAsync(context, "hba_file", ct).ConfigureAwait(false);
        dataFolder = await access.AskAsync(context, "data_directory", ct).ConfigureAwait(false);

        // It reads where it listens only as it starts.
        restarts = !(await access.AskAsync(context, "listen_addresses", ct).ConfigureAwait(false)).Split(',').Any(address => address.Trim() is "*" or "0.0.0.0");
        List<UndoAction> undo =
        [
            new ReloadPostgresUndo(access.Superuser),
            .. restarts ? [new ServiceRunningUndo(access.Service, WasRunning: true)] : Array.Empty<UndoAction>(),
            FileBefore.Capture(context, Path.Combine(dataFolder, NetworkAccess.Certificate)),
            FileBefore.Capture(context, Path.Combine(dataFolder, NetworkAccess.Key)),
            FileBefore.Capture(context, Path.Combine(dataFolder, "postgresql.auto.conf")),
            FileBefore.Capture(context, hbaFile),
            .. await access.EarlierRuleUndoAsync(context, ct).ConfigureAwait(false),
        ];
        if (!await context.Windows.Firewall.ExistsAsync(access.Firewall.Name, ct).ConfigureAwait(false))
        {
            undo.Add(new RemoveFirewallRuleUndo(access.Firewall.Name));
        }

        return new StepChanges(undo, []);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (await access.AskAsync(context, "ssl", ct).ConfigureAwait(false) != "on")
        {
            detail?.Report("turning PostgreSQL's encryption on");
            MakeCertificate(dataFolder);
            context.Faults.At("certificate made");
            foreach (var (setting, value) in new[] { ("ssl_cert_file", NetworkAccess.Certificate), ("ssl_key_file", NetworkAccess.Key), ("ssl", "on") })
            {
                await Psql.RunAsync(context, access.Superuser, $"ALTER SYSTEM SET {setting} = '{value}'", ct).ConfigureAwait(false);
            }
        }

        if (restarts)
        {
            await Psql.RunAsync(context, access.Superuser, "ALTER SYSTEM SET listen_addresses = '*'", ct).ConfigureAwait(false);
        }

        await File.WriteAllTextAsync(hbaFile, NetworkAccessRules.With(await File.ReadAllTextAsync(hbaFile, Encoding.Latin1, ct).ConfigureAwait(false), access.Role), Encoding.Latin1, ct).ConfigureAwait(false);
        context.Faults.At("role let in");
        await access.ReloadAsync(context, async () => await Psql.RunAsync(context, access.Superuser,
            $"SELECT current_setting('ssl') = 'on' AND bool_and(error IS NULL) AND {NetworkAccessRules.CountSql(access.Role)} = {NetworkAccessRules.LineCount} FROM pg_hba_file_rules", ct)
            .ConfigureAwait(false) == "t", ct).ConfigureAwait(false);
        if (restarts)
        {
            detail?.Report("starting PostgreSQL again, as it listened to this PC alone");
            await context.Windows.Services.StopAsync(access.Service, ct).ConfigureAwait(false);
            await context.Windows.Services.StartAsync(access.Service, ct).ConfigureAwait(false);
        }

        if (!await context.Windows.Firewall.ExistsAsync(access.Firewall.Name, ct).ConfigureAwait(false))
        {
            await context.Windows.Firewall.AddAsync(access.Firewall, ct).ConfigureAwait(false);
        }

        await access.RemoveEarlierRuleAsync(context, ct).ConfigureAwait(false);
    }

    // A certificate of PostgreSQL's own, signed by itself: it encrypts, and the password's exchange, bound to it (SCRAM's
    // channel binding), is what tells a PC that it's talking to the server that knows the password.
    private static void MakeCertificate(string folder)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={Dns.GetHostName()}", key, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(30));
        File.WriteAllText(Path.Combine(folder, NetworkAccess.Certificate), certificate.ExportCertificatePem() + "\n");
        File.WriteAllText(Path.Combine(folder, NetworkAccess.Key), key.ExportPkcs8PrivateKeyPem() + "\n");
    }
}

/// <summary>
/// The shop's other PCs let in no more: the role's lines taken out of pg_hba.conf, its connections from them ended, and,
/// once no app's is left, Windows Firewall's rule removed. Encryption stays on. Undone by putting the file and the rule back.
/// </summary>
public sealed class KeepOtherPcsOutStep(NetworkAccess access, string title) : ITransactionStep
{
    private string hbaFile = "";
    private bool closesPort;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        hbaFile = await access.AskAsync(context, "hba_file", ct).ConfigureAwait(false);
        closesPort = !NetworkAccessRules.LetsAnyIn(await WithoutRoleAsync(ct).ConfigureAwait(false))
                     && await context.Windows.Firewall.ExistsAsync(access.Firewall.Name, ct).ConfigureAwait(false);
        List<UndoAction> undo =
        [
            new ReloadPostgresUndo(access.Superuser), FileBefore.Capture(context, hbaFile),
            .. await access.EarlierRuleUndoAsync(context, ct).ConfigureAwait(false),
        ];
        if (closesPort)
        {
            undo.Add(new AddFirewallRuleUndo(access.Firewall));
        }

        return new StepChanges(undo, []);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        await File.WriteAllTextAsync(hbaFile, await WithoutRoleAsync(ct).ConfigureAwait(false), Encoding.Latin1, ct).ConfigureAwait(false);
        await access.ReloadAsync(context, async () => await Psql.RunAsync(context, access.Superuser,
            $"SELECT {NetworkAccessRules.CountSql(access.Role)} = 0 FROM pg_hba_file_rules", ct)
            .ConfigureAwait(false) == "t", ct).ConfigureAwait(false);
        await Psql.RunAsync(context, access.Superuser,
            $"SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE usename = '{access.Role}' AND {PostgresCheck.FromAnotherPc}", ct).ConfigureAwait(false);
        if (closesPort)
        {
            await context.Windows.Firewall.RemoveAsync(access.Firewall.Name, ct).ConfigureAwait(false);
        }

        await access.RemoveEarlierRuleAsync(context, ct).ConfigureAwait(false);
    }

    private async Task<string> WithoutRoleAsync(CancellationToken ct) =>
        NetworkAccessRules.Without(await File.ReadAllTextAsync(hbaFile, Encoding.Latin1, ct).ConfigureAwait(false), access.Role);
}

/// <summary>PostgreSQL told to read its settings again, its files put back: recorded first, so it's done last.</summary>
public sealed record ReloadPostgresUndo(PostgresTarget Superuser) : UndoAction
{
    public override string Describe() => "Had PostgreSQL read its settings again";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct) => Psql.RunAsync(context, Superuser, "SELECT pg_reload_conf()", ct);
}

/// <summary>
/// The app's role's password, for another PC's PostgreSQL, kept in the Windows user installing's pgpass.conf, where the app
/// finds it (the repository's docs/adr/0005), and tried: signed in to the database there as the app will be.
/// </summary>
public sealed class KeepOtherPcsPasswordStep(PostgresTarget server, string database, string password, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(
        new DeleteEmptyFolderUndo(Path.GetDirectoryName(server.PassFile)!), FileBefore.Capture(context, server.PassFile)));

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        AppRole.WriteLine(server.Role, server.PassFile, password, server.Host);
        await Psql.RunInAsync(context, server, database, "SELECT 1", ct).ConfigureAwait(false);
    }
}
