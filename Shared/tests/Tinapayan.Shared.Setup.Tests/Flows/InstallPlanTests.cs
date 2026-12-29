using AwesomeAssertions;

namespace Tinapayan.Shared.Setup.Tests.Flows;

/// <summary>
/// InstallPlanRules: the steps of each install, in their order (docs/adr/0003). The order is what makes the rollback cheap
/// and the service right: the MSI taken over before the Price API's service is made, the service before the Price API
/// is set up, the database copied before it's updated, everything before the swap, and the Price API checked last.
/// </summary>
public class InstallPlanTests
{
    private static InstallPlan Plan(Machine machine, SetupAnswers answers, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, InstallIdentity.Shop(TestApps.WithApi));
        return InstallPlanRules.For(machine, flow.Action(answers), flow.Choose(answers, new FakeHost()), InstallIdentity.Shop(TestApps.WithApi));
    }

    private static IEnumerable<StepKind> Kinds(InstallPlan plan) => plan.Steps.Select(step => step.Kind);

    [Test]
    public void Each_run_is_headed_by_what_it_does_to_TinapayanCafe()
    {
        InstallPlanRules.Heading(SetupAction.Install, Machines.Bare, InstallIdentity.Shop(TestApps.WithApi)).Should().Be("Installing TinapayanCafe 1.0.40");
        InstallPlanRules.Heading(SetupAction.Update, Machines.Installed, InstallIdentity.Shop(TestApps.WithApi)).Should().Be("Updating TinapayanCafe 1.0.33 to 1.0.40");
        InstallPlanRules.Heading(SetupAction.Update, Machines.Installed with { InstalledVersion = "1.0.40" }, InstallIdentity.Shop(TestApps.WithApi))
            .Should().Be("Taking over TinapayanCafe 1.0.40 from its MSI", "the MSI's own version isn't updated to itself");
        InstallPlanRules.Heading(SetupAction.Repair, Machines.SetUp, InstallIdentity.Shop(TestApps.WithApi)).Should().Be("Repairing TinapayanCafe 1.0.40");
        InstallPlanRules.Heading(SetupAction.Uninstall, Machines.SetUp, InstallIdentity.Shop(TestApps.WithApi)).Should().Be("Removing TinapayanCafe 1.0.40",
            "an uninstall headed \"Installing\" reads as the wrong thing happening");
        InstallPlanRules.Heading(SetupAction.RemoveApi, Machines.SetUpWithApi, InstallIdentity.Shop(TestApps.WithApi)).Should().Be("Taking the Price API off this PC");
    }

    [Test]
    public void A_PC_with_nothing_on_it_gets_every_prerequisite_then_PostgreSQL_and_the_Price_API_set_up_started_and_checked()
    {
        var plan = Plan(Machines.Bare, new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = true });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(
            SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
        Kinds(plan).Should().Equal(
            StepKind.CacheSetup, StepKind.StageFiles, StepKind.Service, StepKind.SetUpDatabase, StepKind.MakeSection, StepKind.SetUpApi, StepKind.ReaderAccess,
            StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry,
            StepKind.FirewallRules, StepKind.StartService, StepKind.CheckApi);
        plan.Choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length, "the password made goes to PostgreSQL's install, and is kept");
    }

    [Test]
    public void A_PC_without_the_Price_API_gets_the_app_and_its_database_alone()
    {
        var plan = Plan(Machines.Bare, new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "bakeshop", Api = false });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.PostgreSql);
        Kinds(plan).Should().Equal(
            StepKind.CacheSetup, StepKind.StageFiles, StepKind.SetUpDatabase, StepKind.MakeSection, StepKind.CopyDatabase, StepKind.UpdateDatabase,
            StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry);
        plan.Steps.Single(step => step.Kind == StepKind.UpdateDatabase).Title.Should().Contain("bakeshop");
    }

    [Test]
    public void Someone_elses_PostgreSQL_has_the_typed_password_kept_before_anything_is_made_with_it()
    {
        var plan = Plan(Machines.WithPostgres, new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = true, PostgresPassword = "typed", PostgresPasswordChecked = true });

        var kinds = Kinds(plan).ToList();
        kinds.IndexOf(StepKind.KeepPostgresPassword).Should().BeLessThan(kinds.IndexOf(StepKind.SetUpDatabase));
        plan.Prerequisites.Should().BeEmpty();
    }

    [Test]
    public void An_update_stops_the_Price_API_copies_the_database_aside_and_updates_it_before_the_swap()
    {
        var plan = Plan(Machines.InstalledWithApi, new SetupAnswers());

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().Equal(
            StepKind.CacheSetup, StepKind.StageFiles, StepKind.StopService, StepKind.Service, StepKind.CopyDatabase, StepKind.UpdateDatabase,
            StepKind.SwapFolder, StepKind.Settings, StepKind.Shortcuts, StepKind.UninstallEntry,
            StepKind.FirewallRules, StepKind.StartService, StepKind.CheckApi);
    }

    [Test]
    public void An_update_that_moves_the_app_into_the_shared_database_makes_its_section_and_lets_the_API_read_it_first()
    {
        var plan = Plan(Machines.InstalledWithApi with { DatabaseName = "tinapayancafe", PostgresPasswordKept = true }, new SetupAnswers());

        Kinds(plan).Should().ContainInConsecutiveOrder(
            StepKind.Service, StepKind.MakeSection, StepKind.ReaderAccess, StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.SwapFolder);
        Kinds(plan).Should().NotContain([StepKind.SetUpDatabase, StepKind.SetUpApi], "the roles keep their passwords, and the API its key");
        plan.Steps.Single(step => step.Kind == StepKind.CopyDatabase).Title.Should().Be("Copying TinapayanCafe's section of tinapayan aside, in case the update fails");
        plan.Steps.Single(step => step.Kind == StepKind.UpdateDatabase).Title
            .Should().Be("Bringing tinapayan up to this version, with TinapayanCafe's data from tinapayancafe where it's still there (a backup first)");
    }

    [Test]
    public void An_update_over_the_MSI_takes_its_place_before_the_Price_APIs_service_is_made()
    {
        var plan = Plan(Machines.InstalledWithApi with { MsiProductCode = "{6B88DB2A-D877-4F5E-86BE-23616934330F}" }, new SetupAnswers());

        var kinds = Kinds(plan).ToList();
        kinds.IndexOf(StepKind.RemoveMsi).Should().BeLessThan(kinds.IndexOf(StepKind.Service));
        kinds.IndexOf(StepKind.RemoveMsi).Should().BeGreaterThan(kinds.IndexOf(StepKind.StopService));
        plan.Steps.Single(step => step.Kind == StepKind.RemoveMsi).Title.Should().Contain("1.0.33");
    }

    [Test]
    public void An_update_where_the_Price_API_was_never_set_up_sets_it_up()
    {
        var plan = Plan(Machines.InstalledWithApi with { ApiConfigured = false, PostgresPasswordKept = true }, new SetupAnswers());

        Kinds(plan).Should().Contain(StepKind.SetUpApi).And.NotContain(StepKind.SetUpDatabase);
    }

    [Test]
    public void A_PC_whose_PostgreSQL_was_installed_again_is_set_up_again_with_the_kept_password()
    {
        var plan = Plan(Machines.InstalledWithApi with { PostgresFolder = null, PostgresPasswordKept = true }, new SetupAnswers());

        plan.Prerequisites.Select(step => step.Package).Should().Contain(SetupPackages.PostgreSql);
        Kinds(plan).Should().Contain([StepKind.SetUpDatabase, StepKind.MakeSection, StepKind.SetUpApi, StepKind.ReaderAccess]);
        plan.Choices.PasswordSource.Should().Be(PasswordSource.Kept);
        plan.Choices.PostgresPassword.Should().BeNull("the kept one is read where it's kept, never passed on");
    }

    [Test]
    public void A_repair_puts_the_files_and_the_service_back_and_leaves_the_data_alone()
    {
        var plan = Plan(Machines.SetUpWithApi, new SetupAnswers { Change = SetupAction.Repair });

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().NotContain([StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.SetUpDatabase, StepKind.SetUpApi]);
        Kinds(plan).Should().Contain([StepKind.StageFiles, StepKind.SwapFolder, StepKind.Service, StepKind.StartService, StepKind.CheckApi]);
    }

    [Test]
    public void Adding_the_Price_API_installs_ASPNET_Core_and_sets_it_up()
    {
        var plan = Plan(Machines.SetUp with { PostgresPasswordKept = true }, new SetupAnswers { Change = SetupAction.AddApi });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(SetupPackages.AspNetCoreRuntime);
        Kinds(plan).Should().Contain([StepKind.Service, StepKind.SetUpApi, StepKind.FirewallRules, StepKind.StartService, StepKind.CheckApi]);
        plan.Choices.Api.Should().BeTrue();
    }

    [Test]
    public void Adding_the_Price_API_back_lets_its_role_read_the_data_which_may_have_moved_while_it_was_off()
    {
        var machine = Machines.SetUp with { ApiConfigured = true };

        var plan = Plan(machine, new SetupAnswers { Change = SetupAction.AddApi, PostgresPassword = "typed", PostgresPasswordChecked = true });

        Kinds(plan).Should().Contain(StepKind.ReaderAccess).And.NotContain(StepKind.SetUpApi);
        plan.Choices.PasswordSource.Should().Be(PasswordSource.Ask, "it's postgres that lets it");
    }

    [Test]
    public void Taking_the_Price_API_off_removes_its_service_and_files_and_leaves_the_data()
    {
        var plan = Plan(Machines.SetUpWithApi, new SetupAnswers { Change = SetupAction.RemoveApi });

        Kinds(plan).Should().StartWith([StepKind.StopService, StepKind.RemoveService, StepKind.RemoveFirewallRules]);
        Kinds(plan).Should().NotContain([StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.Service]);
        plan.Choices.Api.Should().BeFalse();
        plan.Choices.Database.Should().Be("tinapayancafe_shop");
    }

    [Test]
    public void An_uninstall_stops_and_removes_the_Price_API_before_the_files_and_leaves_the_data_and_PostgreSQL()
    {
        var plan = Plan(Machines.SetUpWithApi, new SetupAnswers(), uninstall: true);

        plan.Prerequisites.Should().BeEmpty();
        Kinds(plan).Should().Equal(
            StepKind.StopService, StepKind.RemoveService, StepKind.RemoveFirewallRules, StepKind.RemoveFolder,
            StepKind.RemoveShortcuts, StepKind.RemoveSettings, StepKind.RemoveUninstallEntry, StepKind.RemoveCachedSetup);
    }

    [Test]
    public void An_uninstall_of_the_MSIs_install_removes_it_through_Windows_Installer()
    {
        var plan = Plan(Machines.Installed with { MsiProductCode = "{6B88DB2A-D877-4F5E-86BE-23616934330F}" }, new SetupAnswers(), uninstall: true);

        Kinds(plan).Should().Contain(StepKind.RemoveMsi);
    }

    [Test]
    public void On_another_PCs_database_only_PostgreSQLs_tools_are_installed_and_nothing_is_done_to_the_data()
    {
        var plan = Plan(Machines.Bare, new SetupAnswers { Place = DatabasePlace.OtherPc, Server = "office-pc", Database = "tinapayan", RolePassword = "typed" });

        plan.Prerequisites.Select(step => step.Package).Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.PostgreSqlTools);
        Kinds(plan).Should().Equal(StepKind.CacheSetup, StepKind.StageFiles, StepKind.KeepOtherPcsPassword, StepKind.SwapFolder, StepKind.Settings,
            StepKind.Shortcuts, StepKind.UninstallEntry);

        var before = Machines.WithPostgres with { PostgresToolsFolder = @"C:\Program Files\PostgreSQL\19", LetsOtherPcsIn = true };
        Kinds(Plan(before, new SetupAnswers { Place = DatabasePlace.OtherPc, Server = "office-pc", Database = "tinapayan", RolePassword = "typed", PostgresPassword = "postgres's" }))
            .Should().Equal([StepKind.CacheSetup, StepKind.StageFiles, StepKind.KeepOtherPcsPassword, StepKind.KeepPostgresPassword, StepKind.SwapFolder, StepKind.Settings,
                StepKind.Shortcuts, StepKind.UninstallEntry, StepKind.KeepOtherPcsOut], "the data it held before is closed to the others");

        Kinds(Plan(Machines.Installed with { DatabaseServer = "office-pc" }, new SetupAnswers())).Should()
            .NotContain([StepKind.CopyDatabase, StepKind.UpdateDatabase, StepKind.MakeSection, StepKind.KeepOtherPcsPassword], "the app updates it as it opens");
    }

    [Test]
    public void Letting_the_other_PCs_in_comes_once_the_app_is_in_place_or_on_its_own()
    {
        var first = Plan(Machines.Bare, new SetupAnswers { Place = DatabasePlace.ThisPcForOthers, Database = "tinapayan", Api = true });
        Kinds(first).Should().ContainInConsecutiveOrder(StepKind.UninstallEntry, StepKind.LetOtherPcsIn, StepKind.FirewallRules, StepKind.StartService);

        Kinds(Plan(Machines.SetUp, new SetupAnswers { Change = SetupAction.LetOtherPcsIn, PostgresPassword = "typed", PostgresPasswordChecked = true }))
            .Should().Equal(StepKind.CacheSetup, StepKind.KeepPostgresPassword, StepKind.LetOtherPcsIn, StepKind.UninstallEntry);
        Kinds(Plan(Machines.SetUp with { PostgresPasswordKept = true, LetsOtherPcsIn = true }, new SetupAnswers { Change = SetupAction.KeepOtherPcsOut }))
            .Should().Equal(StepKind.CacheSetup, StepKind.KeepOtherPcsOut, StepKind.UninstallEntry);
    }

    [Test]
    public void An_install_where_the_others_were_let_in_before_keeps_them_out_unless_theyre_chosen()
    {
        var before = Machines.WithPostgres with { PostgresPasswordKept = true, LetsOtherPcsIn = true };
        var alone = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false };

        Kinds(Plan(before, alone)).Should().Contain(StepKind.KeepOtherPcsOut).And.NotContain(StepKind.LetOtherPcsIn);
        Kinds(Plan(before, alone with { Place = DatabasePlace.ThisPcForOthers })).Should().Contain(StepKind.LetOtherPcsIn).And.NotContain(StepKind.KeepOtherPcsOut);
        Kinds(Plan(Machines.SetUp with { InstalledVersion = "1.0.39", LetsOtherPcsIn = true }, new SetupAnswers())).Should()
            .NotContain([StepKind.LetOtherPcsIn, StepKind.KeepOtherPcsOut], "an update leaves it as it is");
        Kinds(Plan(Machines.Installed with { LetsOtherPcsIn = true, LetsOtherPcsInByScript = true }, new SetupAnswers { PostgresPassword = "typed" })).Should()
            .Contain(StepKind.LetOtherPcsIn, "the script let them into the database the app has no more");

        new SetupFlow(before, uninstall: false, InstallIdentity.Shop(TestApps.WithApi))
            .Unattended(new UnattendedRequest(false, false, null, null, null), out var unsaid).Should().BeNull();
        unsaid.Place.Should().Be(DatabasePlace.ThisPcForOthers, "IT's run that doesn't say leaves them in");
    }
}
