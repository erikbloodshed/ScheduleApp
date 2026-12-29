using AwesomeAssertions;
using Tinapayan.Shared.Setup;

namespace ScheduleApp.Setup.Tests.Flows;

/// <summary>
/// InstallPlanRules: the steps of each install, in their order (docs/adr/0026). The order is what makes the rollback
/// cheap and the service right: the service before ScheduleApp Server is
/// set up, the database copied before it's updated, everything before the swap, and the server checked last.
/// </summary>
public class InstallPlanTests
{
    private static InstallPlan Plan(Machine machine, SetupAnswers answers, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, ScheduleAppInstall.Shop);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, new FakeHost()), ScheduleAppInstall.Shop);
    }

    private static IEnumerable<StepKind> Kinds(InstallPlan plan) => plan.Steps.Select(step => step.Kind);

    [Test]
    public void Each_run_is_headed_by_what_it_does_to_ScheduleApp()
    {
        InstallPlanRules.Heading(SetupAction.Install, Machines.Bare).Should().Be("Installing ScheduleApp 1.0.40");
        InstallPlanRules.Heading(SetupAction.Update, Machines.InstalledServer).Should().Be("Updating ScheduleApp 1.0.33 to 1.0.40");
        InstallPlanRules.Heading(SetupAction.Repair, Machines.InstalledServer).Should().Be("Repairing ScheduleApp 1.0.33");
        InstallPlanRules.Heading(SetupAction.Uninstall, Machines.InstalledServer).Should().Be("Removing ScheduleApp 1.0.33",
            "an uninstall headed \"Installing\" reads as the wrong thing happening");
        InstallPlanRules.Heading(SetupAction.RemoveServer, Machines.InstalledServer).Should().Be("Taking ScheduleApp Server off this PC");
    }

    [Test]
    public void A_server_PC_with_nothing_on_it_gets_every_prerequisite_then_ScheduleApp_Server_set_up_started_and_checked()
    {
        var plan = Plan(Machines.Bare, new SetupAnswers { Role = PcRole.Server });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(
            SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
        Kinds(plan).Should().Equal(
            StepKind.CacheSetup, StepKind.StageFiles, StepKind.Service, StepKind.SetUpServer, StepKind.CopyDatabase, StepKind.UpdateDatabase,
            StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry,
            StepKind.FirewallRules, StepKind.StartService, StepKind.CheckServer);
        plan.Choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length, "the password made goes to PostgreSQL's install, and is kept");
    }

    [Test]
    public void A_workstation_gets_the_app_alone()
    {
        var plan = Plan(Machines.Bare, new SetupAnswers { Role = PcRole.Workstation, Server = new("https://office-pc:5294", "OFFICE-PC", "1.0.40", "AA", null) });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime);
        Kinds(plan).Should().Equal(StepKind.CacheSetup, StepKind.StageFiles, StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry);
        plan.Steps.Single(step => step.Kind == StepKind.Settings).Title.Should().Contain("office-pc");
    }

    [Test]
    public void An_update_of_the_server_PC_stops_it_copies_its_data_aside_and_updates_it_before_the_swap()
    {
        var plan = Plan(Machines.InstalledServer, new SetupAnswers());

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().Equal(
            StepKind.CacheSetup, StepKind.StageFiles, StepKind.StopService, StepKind.Service, StepKind.CopyDatabase, StepKind.UpdateDatabase,
            StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry,
            StepKind.FirewallRules, StepKind.StartService, StepKind.CheckServer);
    }

    [Test]
    public void An_update_over_setups_own_older_install_copies_the_data_aside_and_updates_it_too()
    {
        var plan = Plan(Machines.InstalledServer with { SetupInstalled = true }, new SetupAnswers());

        plan.Action.Should().Be(SetupAction.Update);
        Kinds(plan).Should().ContainInOrder(StepKind.StopService, StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.SwapFolder, StepKind.StartService);
    }

    [Test]
    public void A_server_whose_PostgreSQL_was_installed_again_is_set_up_again_with_the_kept_password()
    {
        var plan = Plan(Machines.Bare with { InstalledVersion = "1.0.33", HasServer = true, ServerConfigured = true, PostgresPasswordKept = true }, new SetupAnswers());

        plan.Prerequisites.Select(step => step.Package).Should().Contain(SetupPackages.PostgreSql);
        Kinds(plan).Should().Contain(StepKind.SetUpServer);
        plan.Choices.PasswordSource.Should().Be(PasswordSource.Kept);
        plan.Choices.PostgresPassword.Should().BeNull("the kept one is read where it's kept, never passed on");
    }

    [Test]
    public void A_repair_puts_the_files_and_the_service_back_and_leaves_the_data_alone()
    {
        var plan = Plan(Machines.SetupsServer, new SetupAnswers { Change = SetupAction.Repair });

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().NotContain([StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.SetUpServer]);
        Kinds(plan).Should().Contain([StepKind.StageFiles, StepKind.SwapFolder, StepKind.Service, StepKind.StartService, StepKind.CheckServer]);
    }

    [Test]
    public void Pointing_a_workstation_at_another_server_only_changes_its_settings()
    {
        var plan = Plan(Machines.SetupsWorkstation,
            new SetupAnswers { Change = SetupAction.ChangeAddress, Server = new("https://shop-pc:5294", "SHOP-PC", "1.0.40", "AA", null) });

        Kinds(plan).Should().Equal(StepKind.Settings);
        plan.Choices.ServerAddress.Should().Be("https://shop-pc:5294");
    }

    [Test]
    public void Giving_up_the_server_takes_ScheduleApp_Server_away_and_leaves_the_data()
    {
        var plan = Plan(Machines.SetupsServer,
            new SetupAnswers { Change = SetupAction.RemoveServer, Server = new("https://office-pc:5294", "OFFICE-PC", "1.0.40", "AA", null) });

        Kinds(plan).Should().StartWith([StepKind.StopService, StepKind.RemoveService, StepKind.RemoveFirewallRules]);
        Kinds(plan).Should().NotContain([StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.Service]);
        plan.Role.Should().Be(PcRole.Workstation);
    }

    [Test]
    public void An_uninstall_stops_and_removes_ScheduleApp_Server_before_its_files_and_leaves_the_data_and_PostgreSQL()
    {
        var plan = Plan(Machines.SetupsServer, new SetupAnswers(), uninstall: true);

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().Equal(
            StepKind.StopService, StepKind.RemoveService, StepKind.RemoveFirewallRules, StepKind.RemoveFolder,
            StepKind.RemoveShortcuts, StepKind.RemoveSettings, StepKind.RemoveUninstallEntry, StepKind.RemoveCachedSetup);
    }

    [Test]
    public void The_punch_clocks_are_let_in_with_the_server_stopped_and_started_again_and_nothing_else_touched()
    {
        var plan = Plan(Machines.SetupsServer, new SetupAnswers { Change = SetupAction.ChangeClockPort, ClockPort = 8080 });

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().Equal(StepKind.StopService, StepKind.ClockPort, StepKind.FirewallRules, StepKind.StartService, StepKind.CheckServer);
        plan.Steps.Single(step => step.Kind == StepKind.ClockPort).Title.Should().Contain("8080");
    }

    [Test]
    public void The_clocks_port_is_written_with_a_new_servers_settings_and_changed_in_the_ones_there()
    {
        Kinds(Plan(Machines.WithPostgres with { PostgresPasswordKept = true }, new SetupAnswers { Role = PcRole.Server, ClockPort = 8080 }))
            .Should().Contain(StepKind.SetUpServer).And.NotContain(StepKind.ClockPort);
        Kinds(Plan(Machines.InstalledServer, new SetupAnswers { ClockPort = 8080 })).Should().ContainInOrder(StepKind.ClockPort, StepKind.UpdateDatabase);
        Kinds(Plan(Machines.SetupsServer, new SetupAnswers { Change = SetupAction.Repair, ClockPort = 8080 })).Should().Contain(StepKind.ClockPort);
        Kinds(Plan(Machines.InstalledServer with { ClockPort = 8080 }, new SetupAnswers())).Should().NotContain(StepKind.ClockPort, "an update leaves it as it is");
    }
}
