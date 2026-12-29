using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup.Tests.Flows;

/// <summary>
/// StepFactory: a plan's steps made with the install's names (docs/adr/0026), so a test copy of the server never touches
/// the shop's; ScheduleApp Server's settings and the app's as setup writes them.
/// </summary>
public class StepFactoryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "scheduleapp-factory-tests", Guid.NewGuid().ToString("N"));

    private PayloadReader Payload()
    {
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "ScheduleApp.Maui.exe"), "the app");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Tinapayan.Shared.Setup.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Tinapayan.Shared.Setup.Payloads.Payload.App, app)], "1.0.200", setup);
        return Tinapayan.Shared.Setup.Payloads.Payload.Open(setup);
    }

    private static InstallPlan Plan(Machine machine, SetupAnswers answers, InstallIdentity identity, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, identity);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, new FakeHost()), identity);
    }

    [Test]
    public void A_server_PCs_first_install_is_made_of_the_steps_that_do_it_in_their_order()
    {
        using var payload = Payload();
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Role = PcRole.Server, PostgresPassword = "typed", PostgresPasswordChecked = true }, ScheduleAppInstall.Shop);

        var steps = StepFactory.Build(new StepInputs(plan, machine, ScheduleAppInstall.Shop, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(ServiceStep), nameof(KeepBackupsStep), nameof(KeepPostgresPasswordStep), nameof(SetUpServerStep),
            nameof(CopyServerDatabaseStep), nameof(UpdateServerDatabaseStep), nameof(SwapFolderStep), nameof(WriteFileStep), nameof(RegistryKeyStep),
            nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep), nameof(FirewallRulesStep), nameof(StartServiceStep), nameof(CheckServerStep));
    }

    [Test]
    [Arguments(SetupAction.Update)]
    [Arguments(SetupAction.Repair)]
    public void An_update_and_a_repair_keep_the_backups_for_ScheduleApp_Server_and_administrators_too(SetupAction action)
    {
        using var payload = Payload();
        var repairs = action == SetupAction.Repair;
        var machine = repairs ? Machines.SetupsServer : Machines.InstalledServer with { SetupInstalled = true };
        var plan = Plan(machine, new SetupAnswers { Change = repairs ? action : null }, ScheduleAppInstall.Shop);
        plan.Action.Should().Be(action);

        var steps = StepFactory.Build(new StepInputs(plan, machine, ScheduleAppInstall.Shop, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().ContainInConsecutiveOrder(nameof(ServiceStep), nameof(KeepBackupsStep));
    }

    [Test]
    public void A_test_copy_has_no_shortcuts_and_its_service_is_told_its_own_data_folder()
    {
        using var payload = Payload();
        var test = ScheduleAppInstall.ForTest("Test");
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Role = PcRole.Server, PostgresPassword = "typed", PostgresPasswordChecked = true }, test);

        var steps = StepFactory.Build(new StepInputs(plan, machine, test, payload, @"C:\setup.exe"));

        steps.Should().NotContain(step => step is ShortcutStep);
        StepFactory.Service(test).Should().Be(new ServiceConfig("ScheduleAppServerTest", "ScheduleApp (Test) Server",
            "The ScheduleApp app on every PC reaches its database through it, on port 5299, and the punch clocks send their punches to it.",
            $"\"{test.ServiceExe}\" \"--Server:DataFolder={test.ServiceDataFolder}\"", @"NT SERVICE\ScheduleAppServerTest", true));
        StepFactory.FirewallRules(test, 0).Select(rule => rule.Name).Should().Equal("ScheduleApp (Test) Server", "ScheduleApp (Test) Server (setup finding it)");
        test.InstallFolder.Should().EndWith(@"\ScheduleApp-Test");
        test.Database.Should().Be("scheduleapp_setuptest");
        test.ServerRole.Should().Be("scheduleapp_setuptest");
        ScheduleAppInstall.Shop.ServerRole.Should().Be("scheduleapp");
    }

    [Test]
    public void An_uninstall_is_made_of_steps_that_set_things_aside_rather_than_drop_them()
    {
        using var payload = Payload();
        var machine = Machines.InstalledServer with { SetupInstalled = true, SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers(), ScheduleAppInstall.Shop, uninstall: true);

        var steps = StepFactory.Build(new StepInputs(plan, machine, ScheduleAppInstall.Shop, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(StopServiceStep), nameof(RemoveServiceStep), nameof(RemoveFirewallRulesStep), nameof(RemoveFolderStep),
            nameof(RemoveFileStep), nameof(RemoveFileStep), nameof(RegistryKeyStep), nameof(RegistryKeyStep), nameof(RemoveCachedSetupStep));
    }

    [Test]
    public void The_apps_settings_name_its_server_and_the_fingerprint_it_trusts()
    {
        Encoding.UTF8.GetString(StepFactory.InstallationIni(new InstallChoices { ServerAddress = "https://office-pc:5294", ServerFingerprint = "AA:BB" }))
            .Should().Be("[Server]\r\nAddress=https://office-pc:5294\r\nFingerprint=AA:BB\r\n");
        Encoding.UTF8.GetString(StepFactory.InstallationIni(new InstallChoices { ServerAddress = "https://office-pc:5294" }))
            .Should().Be("[Server]\r\nAddress=https://office-pc:5294\r\n");
    }

    [Test]
    public void The_servers_settings_name_its_database_the_clocks_port_and_a_test_copys_own_port()
    {
        var shop = JsonElement.Parse(ServerSettings.Json(ScheduleAppInstall.Shop, "scheduleapp", 8080));
        shop.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().Be($@"Host=localhost;Database=scheduleapp;Username=scheduleapp;Passfile={ScheduleAppInstall.Shop.ServiceDataFolder}\pgpass.conf");
        shop.GetProperty("PunchClocks").GetProperty("Port").GetInt32().Should().Be(8080);
        shop.TryGetProperty("Kestrel", out _).Should().BeFalse("the shop's port is the installed server.json's");

        var test = JsonElement.Parse(ServerSettings.Json(ScheduleAppInstall.ForTest("Test"), "scheduleapp_setuptest", 0));
        test.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().StartWith("Host=localhost;Database=scheduleapp_setuptest;Username=scheduleapp_setuptest;", "a test copy has a role of its own, apart from the shop's, on PostgreSQL's own port");
        test.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Https").GetProperty("Url").GetString().Should().Be("https://*:5299");
        test.GetProperty("Server").GetProperty("Discovery").GetProperty("Port").GetInt32().Should().Be(5299);
    }

    [Test]
    public void The_servers_settings_are_read_as_the_server_reads_them()
    {
        ServerSettings.In(ServerSettings.Json(ScheduleAppInstall.Shop, "our_staff", 8080)).Should().Be(("our_staff", 8080));
        ServerSettings.In("""
            {
              "connectionstrings": { "default": "Host=localhost;database=scheduleapp" },
              // The clocks have sent here for years.
              "punchclocks": { "port": "8080", },
            }
            """).Should().Be(("scheduleapp", 8080));
        ServerSettings.In("{}").Should().Be((null, 0));
        var notSettings = () => ServerSettings.In("[]");
        notSettings.Should().Throw<JsonException>();
    }

    [Test]
    public void The_clocks_port_is_changed_with_everything_else_in_the_settings_kept()
    {
        const string before = """
            { "ConnectionStrings": { "Default": "Host=localhost;Database=scheduleapp;Passfile=C:\\a b\\pgpass.conf" },
              "PunchClocks": { "Address": "192.168.1.5", "Port": 0 }, "Backups": { "ToolsFolder": "D:\\pg" } }
            """;

        var after = ServerSettings.WithClockPort(before, 8080);

        ServerSettings.In(after).Should().Be(("scheduleapp", 8080));
        var settings = JsonElement.Parse(after);
        settings.GetProperty("ConnectionStrings").GetProperty("Default").GetString().Should().Be(@"Host=localhost;Database=scheduleapp;Passfile=C:\a b\pgpass.conf");
        settings.GetProperty("PunchClocks").GetProperty("Address").GetString().Should().Be("192.168.1.5");
        settings.GetProperty("Backups").GetProperty("ToolsFolder").GetString().Should().Be(@"D:\pg");
        ServerSettings.In(ServerSettings.WithClockPort("{}", 8080)).ClockPort.Should().Be(8080);
    }

    [Test]
    public void The_clocks_earlier_port_is_closed_before_the_new_one_is_let_in()
    {
        using var payload = Payload();
        IEnumerable<string> Steps(int now, int wanted)
        {
            var machine = Machines.SetupsServer with { ClockPort = now };
            var plan = Plan(machine, new SetupAnswers { Change = SetupAction.ChangeClockPort, ClockPort = wanted }, ScheduleAppInstall.Shop);
            return StepFactory.Build(new StepInputs(plan, machine, ScheduleAppInstall.Shop, payload, @"C:\setup.exe")).Select(step => step.GetType().Name);
        }

        Steps(0, 8080).Should().Equal(nameof(StopServiceStep), nameof(ClockPortStep), nameof(FirewallRulesStep), nameof(StartServiceStep), nameof(CheckServerStep));
        Steps(8080, 8081).Should().Equal(
            nameof(StopServiceStep), nameof(ClockPortStep), nameof(RemoveFirewallRulesStep), nameof(FirewallRulesStep), nameof(StartServiceStep), nameof(CheckServerStep));
        StepFactory.FirewallRules(ScheduleAppInstall.Shop, 8080).Select(rule => (rule.Name, rule.Protocol, rule.Port)).Should().Equal(
            ("ScheduleApp Server", "TCP", 5294), ("ScheduleApp Server (setup finding it)", "UDP", 5294), ("ScheduleApp Server (punch clocks)", "TCP", 8080));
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
