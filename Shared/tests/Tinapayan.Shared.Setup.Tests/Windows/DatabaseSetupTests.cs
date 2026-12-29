using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// What setup sets up for the app and the Price API (docs/adr/0003), short of PostgreSQL's roles, which need its postgres
/// password: the app's role's line in the Windows user's pgpass.conf, the database left to the app where the user has
/// none, the app's --update-database as setup reads its ending, and the Price API's settings.
/// </summary>
public class DatabaseSetupTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static ApiDescription Api => TestApps.WithApi.Api!;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-database-setup-tests", Guid.NewGuid().ToString("N"));

    private string PassFile => Path.Combine(root, "postgresql", "pgpass.conf");

    private TransactionContext Context(IProgramRunner? programs = null)
    {
        var windows = new FakeWindows();
        return new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [], Windows = windows.Ports with { Programs = programs ?? new ProcessRunner() } };
    }

    [Test]
    public void The_roles_line_takes_the_place_of_its_old_one_first_and_the_users_other_lines_stay()
    {
        AppRole.IsKnownIn(TestApps.WithApi.Role, PassFile).Should().BeFalse("there's no file");
        Directory.CreateDirectory(Path.GetDirectoryName(PassFile)!);
        File.WriteAllText(PassFile, "*:*:*:tinapayancafe:stale\r\nlocalhost:5432:*:tinapayancafe:old\r\nlocalhost:5432:*:postgres:theirs\r\nlocalhost:5433:*:tinapayancafe:another\r\n");

        AppRole.WriteLine(TestApps.WithApi.Role, PassFile, "new");

        File.ReadAllLines(PassFile).Should().Equal(
            "localhost:5432:*:tinapayancafe:new", "*:*:*:tinapayancafe:stale", "localhost:5432:*:postgres:theirs", "localhost:5433:*:tinapayancafe:another");
        PgPassRules.PasswordOf(File.ReadAllLines(PassFile), "localhost", 5432, "tinapayancafe_shop", "tinapayancafe")
            .Should().Be("new", "libpq takes the first line that matches, and an older one for any host mustn't win");
        AppRole.IsKnownIn(TestApps.WithApi.Role, PassFile).Should().BeTrue();
    }

    [Test]
    public void PostgreSQL_is_set_up_for_the_user_signed_in_not_the_administrator_whose_password_Windows_took()
    {
        var clerk = new System.Security.Principal.SecurityIdentifier("S-1-5-21-1-2-3-1001");
        var admin = new System.Security.Principal.SecurityIdentifier("S-1-5-21-1-2-3-500");
        const string own = @"C:\Users\admin\AppData\Roaming\postgresql\pgpass.conf";
        string? Profiles(System.Security.Principal.SecurityIdentifier user) => user.Equals(clerk) ? @"C:\Users\clerk" : null;

        SignedInUser.PassFileFor(clerk, admin, own, Profiles).Should().Be(@"C:\Users\clerk\AppData\Roaming\postgresql\pgpass.conf");
        SignedInUser.PassFileFor(admin, admin, own, Profiles).Should().Be(own, "setup runs as the user signed in");
        SignedInUser.PassFileFor(null, admin, own, Profiles).Should().Be(own, "nobody's signed in: the recovery task, a remote tool");
        SignedInUser.PassFileFor(new("S-1-5-21-1-2-3-1002"), admin, own, Profiles).Should().Be(own, "a user whose profile Windows doesn't list");
    }

    [Test]
    public async Task The_Price_API_answering_that_its_database_is_behind_is_the_check_only_where_the_database_was_left_to_the_app()
    {
        var test = InstallIdentity.ForTest(TestApps.WithApi, "Check");
        var windows = new FakeWindows();
        windows.Services.Add(StepFactory.Service(test), ServiceState.Running);
        var context = new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [], Windows = windows.Ports };
        using var listener = new System.Net.HttpListener { Prefixes = { $"http://localhost:{test.Port}/" } };
        listener.Start();
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var call = await listener.GetContextAsync();
                    call.Response.StatusCode = 503;
                    await call.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("""{"error":"TinapayanCafe's database is out of date: open the app"}"""));
                    call.Response.Close();
                }
            }
            catch (Exception stopped) when (stopped is System.Net.HttpListenerException or ObjectDisposedException)
            {
                // The test stopped the listener.
            }
        }, Cancellation);

        await new CheckApiStep(test, "1.0.200", () => true, "Checking") { WaitFor = TimeSpan.FromSeconds(10) }.RunAsync(context, null, Cancellation);

        var waited = () => new CheckApiStep(test, "1.0.200", () => false, "Checking") { WaitFor = TimeSpan.FromSeconds(1) }.RunAsync(context, null, Cancellation);
        (await waited.Should().ThrowAsync<TimeoutException>()).WithMessage("*503, TinapayanCafe's database is out of date*");
        listener.Stop();
    }

    [Test]
    public async Task A_step_on_the_database_is_left_to_the_app_where_the_user_has_no_password_for_its_role()
    {
        var copy = new RecordingStep();
        var step = new AsAppRoleStep(copy, TestApps.WithApi.Role, PassFile);
        var said = new List<string>();

        (await step.CaptureAsync(Context(), Cancellation)).Undo.Should().BeEmpty();
        await step.RunAsync(Context(), new Recorded(said), Cancellation);

        step.Skipped.Should().BeTrue();
        copy.Ran.Should().BeFalse();
        said.Should().ContainSingle().Which.Should().Contain("left to the app");

        AppRole.WriteLine(TestApps.WithApi.Role, PassFile, "known");
        await step.CaptureAsync(Context(), Cancellation);
        await step.RunAsync(Context(), null, Cancellation);
        step.Skipped.Should().BeFalse();
        copy.Ran.Should().BeTrue();
    }

    [Test]
    public async Task The_apps_update_runs_on_the_installed_database_as_the_user_and_its_ending_is_read_as_it_means()
    {
        var programs = new FakePrograms();
        var staged = Path.Combine(root, "TinapayanCafe.new");
        var target = new PostgresTarget(@"C:\Program Files\PostgreSQL\19\bin", 5432, TestApps.WithApi.Role, PassFile);

        await new UpdateDatabaseStep(TestApps.WithApi, staged, target, "tinapayancafe_shop", null, "Updating").RunAsync(Context(programs), null, Cancellation);
        programs.Ran.Should().Be($"{staged}\\TinapayanCafe.Maui.exe --update-database");
        programs.Environment.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["ConnectionStrings__Default"] = "Host=localhost;Database=tinapayancafe_shop;Username=tinapayancafe",
            ["PGPASSFILE"] = PassFile,
        });

        await new UpdateDatabaseStep(TestApps.WithApi, staged, target, "tinapayan", "tinapayancafe", "Updating").RunAsync(Context(programs), null, Cancellation);
        programs.Environment.Should().Contain("Database__MoveFrom", "tinapayancafe").And.ContainKey("ConnectionStrings__Default");

        programs.Result = new ProgramResult(3, "tinapayancafe_shop is behind, but the backups folder is kept for another Windows user", "");
        var leftToApp = new UpdateDatabaseStep(TestApps.WithApi, staged, target, "tinapayancafe_shop", null, "Updating");
        await leftToApp.RunAsync(Context(programs), null, Cancellation);
        leftToApp.LeftToApp.Should().BeTrue("nothing changed, and the app updates it as it next opens");

        programs.Result = new ProgramResult(1, "", "This database was updated by a newer version of TinapayanCafe.");
        var refused = () => new UpdateDatabaseStep(TestApps.WithApi, staged, target, "tinapayancafe_shop", null, "Updating").RunAsync(Context(programs), null, Cancellation);
        (await refused.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*won't update tinapayancafe_shop: This database was updated by a newer version*");

        programs.Result = new ProgramResult(2, "", "tinapayancafe_shop couldn't be brought up to this version: pg_dump wasn't found");
        var failed = () => new UpdateDatabaseStep(TestApps.WithApi, staged, target, "tinapayancafe_shop", null, "Updating").RunAsync(Context(programs), null, Cancellation);
        (await failed.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*pg_dump wasn't found");
    }

    [Test]
    public void The_Price_APIs_settings_keep_its_key_and_what_else_they_hold_and_name_the_role_it_reads_as()
    {
        var folder = Path.Combine(root, "PriceApi");
        Directory.CreateDirectory(folder);
        ApiSettings.IsConfigured(Api, folder).Should().BeFalse();

        var made = JsonDocument.Parse(ApiSettings.Json(folder, InstallIdentity.Shop(TestApps.WithApi), "newkey", out var keyMade)).RootElement;
        keyMade.Should().BeTrue();
        made.GetProperty("PriceApi").GetProperty("Key").GetString().Should().Be("newkey");
        made.GetProperty("Database").GetProperty("ReadOnlyUser").GetString().Should().Be("tinapayancafe_reader");
        made.TryGetProperty("Kestrel", out _).Should().BeFalse("the shop's port is the one beside the Price API");

        File.WriteAllText(Path.Combine(folder, "priceapi.json"), """{ "PriceApi": { "Key": "kept" }, "Serilog": { "Level": "Debug" } }""");
        var kept = JsonDocument.Parse(ApiSettings.Json(folder, InstallIdentity.ForTest(TestApps.WithApi, "Test"), "newkey", out keyMade)).RootElement;
        keyMade.Should().BeFalse("the shop's other apps have the key it had");
        kept.GetProperty("PriceApi").GetProperty("Key").GetString().Should().Be("kept");
        kept.GetProperty("Serilog").GetProperty("Level").GetString().Should().Be("Debug");
        kept.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Http").GetProperty("Url").GetString().Should().Be("http://*:5297");
        kept.GetProperty("Database").GetProperty("ReadOnlyUser").GetString().Should().Be("tinapayancafe_reader_test", "a test copy's own, so the shop's Price API keeps its password");

        File.WriteAllBytes(Path.Combine(folder, "priceapi.json"), ApiSettings.Json(folder, InstallIdentity.Shop(TestApps.WithApi), "newkey", out _));
        ApiSettings.IsConfigured(Api, folder).Should().BeFalse("its pgpass.conf has no password for its role");
        File.WriteAllText(Path.Combine(folder, "pgpass.conf"), "localhost:5432:*:tinapayancafe_reader:secret\n");
        ApiSettings.IsConfigured(Api, folder).Should().BeTrue();
        ApiSettings.KeyOf(Api, folder).Should().Be("kept");
    }

    [Test]
    public void A_prerequisite_checked_by_its_signature_is_one_the_named_organisation_signed()
    {
        // .NET's own libraries carry Microsoft's Authenticode signature, as WebView2's installers do.
        var signed = typeof(object).Assembly.Location;
        Prerequisites.IsSignedBy(signed, "Microsoft Corporation").Should().BeTrue();
        Prerequisites.IsSignedBy(signed, "EnterpriseDB Corporation").Should().BeFalse("Windows trusts it, but someone else signed it");

        Directory.CreateDirectory(root);
        var unsigned = Path.Combine(root, "MicrosoftEdgeWebview2Setup.exe");
        File.WriteAllBytes(unsigned, Encoding.ASCII.GetBytes("MZ not signed at all"));
        Prerequisites.IsSignedBy(unsigned, "Microsoft Corporation").Should().BeFalse();
    }

    private sealed class RecordingStep : ITransactionStep
    {
        public bool Ran { get; private set; }

        public string Title => "Copying the database aside";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

        public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            Ran = true;
            return Task.CompletedTask;
        }
    }

    private sealed class Recorded(List<string> said) : IProgress<string>
    {
        public void Report(string value) => said.Add(value);
    }

    private sealed class FakePrograms : IProgramRunner
    {
        public ProgramResult Result { get; set; } = new(0, "tinapayancafe_shop is up to date: nothing to apply", "");

        public string? Ran { get; private set; }

        public IReadOnlyDictionary<string, string>? Environment { get; private set; }

        public Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
            IProgress<string>? lines, CancellationToken ct)
        {
            Ran = $"{program} {string.Join(' ', arguments)}";
            Environment = environment;
            return Task.FromResult(Result);
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }
}
