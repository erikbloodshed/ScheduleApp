using System.Text;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Tests.Flows;

/// <summary>
/// StepFactory: a plan's steps made with the install's names (docs/adr/0003), so a test copy never touches the shop's; the
/// steps on the database run as the app's role only where the user installing has its password.
/// </summary>
public class StepFactoryTests : IDisposable
{
    private const string UserPassFile = @"C:\Users\someone\AppData\Roaming\postgresql\pgpass.conf";

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-factory-tests", Guid.NewGuid().ToString("N"));

    private PayloadReader Payload()
    {
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "TinapayanCafe.Maui.exe"), "the app");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Setup.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Setup.Payloads.Payload.App, app)], "1.0.200", setup);
        return Setup.Payloads.Payload.Open(setup);
    }

    private static InstallPlan Plan(Machine machine, SetupAnswers answers, InstallIdentity identity, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, identity);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.Choose(answers, new FakeHost()), identity);
    }

    private static IReadOnlyList<ITransactionStep> Build(InstallPlan plan, Machine machine, InstallIdentity identity, PayloadReader payload) =>
        StepFactory.Build(new StepInputs(plan, machine, identity, payload, @"C:\setup.exe", UserPassFile));

    [Test]
    public void A_first_install_with_the_Price_API_is_made_of_the_steps_that_do_it_in_their_order()
    {
        using var payload = Payload();
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = true, PostgresPassword = "typed", PostgresPasswordChecked = true }, InstallIdentity.Shop(TestApps.WithApi));

        var steps = Build(plan, machine, InstallIdentity.Shop(TestApps.WithApi), payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(ServiceStep), nameof(KeepPostgresPasswordStep), nameof(SetUpDatabaseStep),
            nameof(MakeSectionStep), nameof(SetUpApiStep), nameof(ReaderAccessStep), nameof(AsAppRoleStep), nameof(AsAppRoleStep), nameof(SwapFolderStep), nameof(WriteFileStep), nameof(WriteFileStep),
            nameof(RegistryKeyStep), nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep), nameof(FirewallRulesStep),
            nameof(StartServiceStep), nameof(CheckApiStep));
        steps.OfType<AsAppRoleStep>().Select(step => step.Step.GetType().Name).Should().Equal(nameof(CopySectionStep), nameof(UpdateDatabaseStep));
    }

    [Test]
    public void A_database_the_shop_gave_the_app_alone_is_copied_whole()
    {
        using var payload = Payload();
        var machine = Machines.Installed with { SetupVersion = "1.0.200" };

        var steps = Build(Plan(machine, new SetupAnswers(), InstallIdentity.Shop(TestApps.WithApi)), machine, InstallIdentity.Shop(TestApps.WithApi), payload);

        steps.OfType<AsAppRoleStep>().Select(step => step.Step.GetType().Name).Should().Equal(nameof(CopyDatabaseStep), nameof(UpdateDatabaseStep));
    }

    [Test]
    public void An_update_over_the_MSI_without_the_Price_API_takes_its_place_and_sets_PostgreSQL_up_for_nobody_again()
    {
        using var payload = Payload();
        var machine = Machines.Installed with { SetupVersion = "1.0.200", MsiProductCode = "{6B88DB2A-D877-4F5E-86BE-23616934330F}" };
        var plan = Plan(machine, new SetupAnswers(), InstallIdentity.Shop(TestApps.WithApi));

        var steps = Build(plan, machine, InstallIdentity.Shop(TestApps.WithApi), payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(RemoveMsiStep), nameof(AsAppRoleStep), nameof(AsAppRoleStep), nameof(SwapFolderStep),
            nameof(WriteFileStep), nameof(RegistryKeyStep), nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep));
    }

    [Test]
    public void A_test_copy_has_no_shortcuts_and_its_service_is_told_its_own_data_folder()
    {
        using var payload = Payload();
        var test = InstallIdentity.ForTest(TestApps.WithApi, "Test");
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Place = DatabasePlace.ThisPc, Database = test.Database, Api = true, PostgresPassword = "typed", PostgresPasswordChecked = true }, test);

        var steps = Build(plan, machine, test, payload);

        steps.Should().NotContain(step => step is ShortcutStep);
        StepFactory.Service(test).Should().Be(new ServiceConfig("TinapayanCafePriceApiTest", "TinapayanCafe (Test) Price API",
            "Serves TinapayanCafe's menu and prices, read-only, to the shop's other apps on port 5297.",
            $"\"{test.ServiceExe}\" --data-folder \"{test.ServiceDataFolder}\"", @"NT SERVICE\TinapayanCafePriceApiTest", true));
        StepFactory.Service(InstallIdentity.Shop(TestApps.WithApi)).CommandLine.Should().Be($"\"{InstallIdentity.Shop(TestApps.WithApi).ServiceExe}\"", "the shop's reads the shop's data folder");
        StepFactory.FirewallRules(test).Should().Equal(new FirewallRule("TinapayanCafe (Test) Price API", "TCP", 5297,
            "Lets the shop's other apps, on its other PCs, read the menu and prices from the TinapayanCafe Price API."));
        StepFactory.FirewallRules(InstallIdentity.Shop(TestApps.WithApi)).Single().Name.Should().Be("TinapayanCafe Price API", "as the MSI named it");
        test.InstallFolder.Should().EndWith(@"\TinapayanCafe-Test");
        test.Database.Should().Be("tinapayan_setuptest");
        test.EarlierDatabase.Should().Be("tinapayancafe_setuptest", "a test of the move never reads the shop's");
    }

    [Test]
    public void An_uninstall_is_made_of_steps_that_set_things_aside_rather_than_drop_them()
    {
        using var payload = Payload();
        var machine = Machines.SetUpWithApi with { SetupVersion = "1.0.200", InstalledVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers(), InstallIdentity.Shop(TestApps.WithApi), uninstall: true);

        var steps = Build(plan, machine, InstallIdentity.Shop(TestApps.WithApi), payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(StopServiceStep), nameof(RemoveServiceStep), nameof(RemoveFirewallRulesStep), nameof(RemoveFolderStep),
            nameof(RemoveFileStep), nameof(RemoveFileStep), nameof(RegistryKeyStep), nameof(RegistryKeyStep), nameof(RemoveCachedSetupStep));
    }

    [Test]
    public void The_settings_beside_the_app_name_its_database()
    {
        Encoding.UTF8.GetString(StepFactory.InstallationIni("tinapayancafe_shop")).Should().Be("[Database]\r\nName=tinapayancafe_shop\r\n");
        Encoding.UTF8.GetString(StepFactory.InstallationIni("tinapayan", server: "office-pc")).Should().Be("[Database]\r\nName=tinapayan\r\nServer=office-pc\r\n");
        Encoding.UTF8.GetString(StepFactory.InstallationIni("tinapayan", "tinapayancafe"))
            .Should().Be("[Database]\r\nName=tinapayan\r\nMoveFrom=tinapayancafe\r\n", "the app moves its data where setup left that to it");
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
