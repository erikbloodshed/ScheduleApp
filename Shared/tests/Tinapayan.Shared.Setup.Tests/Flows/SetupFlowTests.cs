using AwesomeAssertions;

namespace Tinapayan.Shared.Setup.Tests.Flows;

/// <summary>
/// SetupFlow: what setup asks on a PC, from what's installed there, and what's chosen in the end (docs/adr/0003): a first
/// install is asked its database and whether it runs the Price API, the postgres password only where someone else
/// installed PostgreSQL and there's a role to make, an update asks nothing, a run for IT takes its answers from the
/// command line.
/// </summary>
public class SetupFlowTests
{
    private static SetupFlow Flow(Machine machine, bool uninstall = false) => new(machine, uninstall, InstallIdentity.Shop(TestApps.WithApi));

    [Test]
    public void A_first_install_asks_where_the_database_is_its_name_then_the_Price_API_then_to_go_ahead()
    {
        var flow = Flow(Machines.Bare);

        flow.Start.Should().Be(SetupStart.FirstInstall);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Place);
        flow.Next(new SetupAnswers { Place = DatabasePlace.ThisPc }).Should().Be(SetupQuestion.Database);
        flow.DefaultDatabase.Should().Be("tinapayan");
        flow.Next(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan" }).Should().Be(SetupQuestion.Api);
        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "bakeshop", Api = true };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm, "setup installs PostgreSQL, so it makes the password");
        flow.Next(answers with { Confirmed = true }).Should().BeNull();

        var choices = flow.Choose(answers, new FakeHost());
        choices.Database.Should().Be("bakeshop");
        choices.Api.Should().BeTrue();
        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length);
        choices.PostgresPortTaken.Should().BeFalse();
    }

    [Test]
    public void Run_by_the_setup_of_all_the_apps_it_asks_only_whats_left()
    {
        var request = new UnattendedRequest(Uninstall: false, Repair: false, Database: null, Api: null, PostgresPassword: null);

        var here = Flow(Machines.Bare).Told(request with { LetsOtherPcsIn = true });
        here.Should().Be(new SetupAnswers { Place = DatabasePlace.ThisPcForOthers, Database = "tinapayan" });
        Flow(Machines.Bare).Next(here).Should().Be(SetupQuestion.Api);
        Flow(Machines.Bare).Told(request with { LetsOtherPcsIn = false }).Place.Should().Be(DatabasePlace.ThisPc);
        var away = Flow(Machines.Bare).Told(request with { Server = "office-pc" });
        Flow(Machines.Bare).Next(away).Should().Be(SetupQuestion.RolePassword, "each app has its own");
        Flow(Machines.Bare).Told(request).Should().Be(new SetupAnswers(), "told nothing, it asks it all");

        Flow(Machines.InstalledWithApi).Next(Flow(Machines.InstalledWithApi).Told(request)).Should().BeNull("an update was gone ahead with there");
        Flow(Machines.SetUp).Next(Flow(Machines.SetUp).Told(request)).Should().Be(SetupQuestion.Change);
    }

    [Test]
    public void A_first_install_offers_the_database_installed_here_before()
    {
        Flow(Machines.Bare with { DatabaseName = "tinapayancafe_shop" }).DefaultDatabase.Should().Be("tinapayancafe_shop");
    }

    [Test]
    public void Setup_installing_PostgreSQL_where_its_port_is_taken_says_so_in_its_choices()
    {
        Flow(Machines.Bare).Choose(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false }, new FakeHost { Taken = [5432] })
            .PostgresPortTaken.Should().BeTrue();
        Flow(Machines.WithPostgres).Choose(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false, PostgresPassword = "typed" }, new FakeHost { Taken = [5432] })
            .PostgresPortTaken.Should().BeFalse("PostgreSQL is what listens there");
    }

    [Test]
    public void Someone_elses_PostgreSQL_has_its_password_asked_and_checked_before_its_taken()
    {
        var flow = Flow(Machines.WithPostgres);
        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false };

        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(answers with { PostgresPassword = "typed" }).Should().Be(SetupQuestion.PostgresPassword, "it's checked before it's taken");
        flow.Next(answers with { PostgresPassword = "typed", PostgresPasswordChecked = true }).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(answers with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Ask);
        choices.PostgresPassword.Should().Be("typed");
    }

    [Test]
    public void A_PostgreSQL_uninstalled_with_its_data_left_has_its_old_password_asked_unchecked()
    {
        var flow = Flow(Machines.Bare with { PostgresDataLeft = true });
        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false };

        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(answers with { PostgresPassword = "old" }).Should().Be(SetupQuestion.Confirm, "there's no PostgreSQL to check it against until it's installed again");
    }

    [Test]
    public void A_user_set_up_already_is_asked_the_password_on_a_first_install_as_the_apps_section_is_made_with_it()
    {
        var flow = Flow(Machines.WithPostgres with { RolePasswordKnown = true });

        flow.Next(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false }).Should().Be(SetupQuestion.PostgresPassword);
    }

    [Test]
    public void An_update_of_an_app_with_a_database_of_its_own_moves_it_into_the_one_the_apps_share_and_says_so()
    {
        var machine = Machines.InstalledWithApi with { DatabaseName = "tinapayancafe" };
        var flow = Flow(machine);

        flow.UpdateText.Should().Contain("The data moves into tinapayan, the one database the shop's apps share")
            .And.Contain("tinapayancafe is kept as it is, read-only");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.PostgresPassword, "the section is made as postgres");
        Flow(machine with { PostgresPasswordKept = true }).Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(new SetupAnswers(), new FakeHost());
        choices.Should().Match<InstallChoices>(chosen => chosen.Database == "tinapayan" && chosen.MoveFrom == "tinapayancafe" && chosen.MakesSection);
        Flow(machine with { DatabaseName = null }).Choose(new SetupAnswers(), new FakeHost()).MoveFrom
            .Should().Be("tinapayancafe", "an install nothing recorded the database of had the app's own");

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out _).Should().Contain("--postgres-password");
        foreach (var named in new[] { "tinapayancafe", "tinapayan" })
        {
            flow.Unattended(new UnattendedRequest(false, false, named, null, "secret"), out var answers).Should().BeNull(named);
            flow.DatabaseAfter(answers).Should().Be("tinapayan", named);
        }
    }

    [Test]
    public void An_update_of_an_app_already_in_the_shared_database_moves_nothing_and_says_nothing_of_it()
    {
        var flow = Flow(Machines.InstalledWithApi with { DatabaseName = "tinapayan" });

        flow.UpdateText.Should().Contain("its database (tinapayan)").And.NotContain("moves");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.Choose(new SetupAnswers(), new FakeHost()).Should().Match<InstallChoices>(chosen => !chosen.MakesSection && chosen.MoveFrom == "tinapayancafe",
            "the app moves the data itself where another Windows user's update left it to it");
    }

    [Test]
    public void A_first_install_where_the_app_was_before_offers_the_shared_database_and_refuses_the_one_it_had()
    {
        var flow = Flow(Machines.Bare with { DatabaseName = "tinapayancafe" });

        flow.DefaultDatabase.Should().Be("tinapayan");
        flow.DatabaseProblem(new SetupAnswers { Database = " TinapayanCafe " }).Should().Contain("setup moves what's in it into tinapayan");
        flow.Unattended(new UnattendedRequest(false, false, "tinapayancafe", null, null), out _).Should().Contain("setup moves what's in it into tinapayan");
        flow.Choose(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "bakeshop", Api = false }, new FakeHost()).MoveFrom
            .Should().BeNull("only the shared database takes the app's data in");
    }

    [Test]
    public void An_update_asks_nothing_and_keeps_the_database_and_the_Price_API()
    {
        var flow = Flow(Machines.InstalledWithApi);

        flow.Start.Should().Be(SetupStart.Update);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.UpdateText.Should().Contain("updates it to 1.0.40").And.Contain("its database (tinapayancafe_shop) and the Price API");
        var choices = flow.Choose(new SetupAnswers(), new FakeHost());
        choices.Database.Should().Be("tinapayancafe_shop");
        choices.Api.Should().BeTrue();
        choices.PasswordSource.Should().Be(PasswordSource.None);
    }

    [Test]
    public void An_update_by_a_user_with_no_password_for_the_role_asks_no_postgres_password()
    {
        Flow(Machines.InstalledWithApi with { RolePasswordKnown = false }).Next(new SetupAnswers())
            .Should().Be(SetupQuestion.Confirm, "the role is there, its password another user's: the app updates the database as it opens");
    }

    [Test]
    public void A_newer_TinapayanCafe_installed_is_left_alone()
    {
        var flow = Flow(Machines.InstalledWithApi with { InstalledVersion = "1.0.52" });

        flow.Start.Should().Be(SetupStart.Newer);
        flow.Next(new SetupAnswers()).Should().BeNull();
        flow.Refusal.Should().Contain("1.0.52 is installed on this PC, newer than this setup's 1.0.40");
    }

    [Test]
    public void An_MSIs_API_on_another_PCs_database_is_left_alone_saying_where_it_goes()
    {
        var machine = Machines.InstalledWithApi with { DatabaseServer = "office-pc" };
        var flow = Flow(machine);

        flow.Start.Should().Be(SetupStart.ApiAwayFromDatabase);
        flow.Next(new SetupAnswers()).Should().BeNull();
        flow.Refusal.Should().Contain("run this setup on office-pc");
        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out _).Should().Be(flow.Refusal);
        new SetupFlow(machine, uninstall: true, Flow(machine).Identity).Refusal.Should().BeNull("it can still be uninstalled");
        Flow(machine with { HasApi = false }).Refusal.Should().BeNull();
        Flow(Machines.InstalledWithApi).Refusal.Should().BeNull();
    }

    [Test]
    public void Setup_run_again_offers_the_Price_API_added_or_taken_off_a_repair_and_an_uninstall()
    {
        Flow(Machines.SetUp).ChangeOptions
            .Should().Equal(SetupAction.AddApi, SetupAction.LetOtherPcsIn, SetupAction.Repair, SetupAction.Uninstall);
        Flow(Machines.SetUpWithApi with { LetsOtherPcsIn = true }).ChangeOptions
            .Should().Equal(SetupAction.RemoveApi, SetupAction.KeepOtherPcsOut, SetupAction.Repair, SetupAction.Uninstall);
        Flow(Machines.SetUpWithApi).Describe(SetupAction.RemoveApi).Title.Should().Be("Remove the Price API");
        Flow(Machines.SetUpWithApi).NowText.Should().Contain("and the Price API");
    }

    [Test]
    public void The_Price_API_added_asks_the_postgres_password_where_its_role_is_to_be_made_on_someone_elses_PostgreSQL()
    {
        var flow = Flow(Machines.SetUp);
        var answers = new SetupAnswers { Change = SetupAction.AddApi };

        flow.ApiAfter(answers).Should().BeTrue();
        flow.Needs(answers).AspNetCoreRuntime.Should().BeTrue();
        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        Flow(Machines.SetUp with { PostgresPasswordKept = true }).Next(answers).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_newer_setup_where_an_older_one_is_installed_updates_it_rather_than_offering_a_repair()
    {
        var flow = Flow(Machines.SetUpWithApi with { InstalledVersion = "1.0.33" });

        flow.Start.Should().Be(SetupStart.Update);
        flow.Action(new SetupAnswers { Change = SetupAction.Repair }).Should().Be(SetupAction.Update, "an update brings the database up to this version too");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_typed_database_name_is_taken_trimmed_and_lower_cased_and_one_that_cant_be_one_is_asked_again()
    {
        var flow = Flow(Machines.Bare);

        foreach (var typed in new[] { "", " Shop-PC ", "2026", "postgres", "shop_restoring" })
        {
            flow.Next(new SetupAnswers { Place = DatabasePlace.ThisPc, Database = typed }).Should().Be(SetupQuestion.Database, typed);
            Flow(Machines.Bare).DatabaseProblem(new SetupAnswers { Database = typed }).Should().NotBeNull(typed);
        }

        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = " Bakeshop ", Api = false };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        flow.DatabaseAfter(answers).Should().Be("bakeshop");
        flow.Choose(answers, new FakeHost()).Database.Should().Be("bakeshop");
    }

    [Test]
    public void A_typed_postgres_password_with_a_double_quote_is_asked_again_as_it_couldnt_reach_PostgreSQLs_installer_whole()
    {
        var flow = Flow(Machines.Bare with { PostgresDataLeft = true });
        var answers = new SetupAnswers { Place = DatabasePlace.ThisPc, Database = "tinapayan", Api = false };

        flow.Next(answers with { PostgresPassword = "pa\"ss" }).Should().Be(SetupQuestion.PostgresPassword);
        SetupFlow.PostgresPasswordProblem(answers with { PostgresPassword = "pa\"ss" }).Should().Contain("double quote");
        flow.Next(answers with { PostgresPassword = "pass" }).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_repair_and_taking_the_Price_API_off_ask_nothing_more()
    {
        var flow = Flow(Machines.SetUpWithApi with { ApiConfigured = false });

        flow.Next(new SetupAnswers { Change = SetupAction.Repair }).Should().Be(SetupQuestion.Confirm);
        flow.Next(new SetupAnswers { Change = SetupAction.RemoveApi }).Should().Be(SetupQuestion.Confirm);
        flow.ApiAfter(new SetupAnswers { Change = SetupAction.RemoveApi }).Should().BeFalse();
    }

    [Test]
    public void A_run_for_IT_installs_with_nothing_given_where_setup_installs_PostgreSQL()
    {
        var flow = Flow(Machines.Bare);

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out var answers).Should().BeNull();
        answers.Database.Should().Be("tinapayan");
        answers.Api.Should().BeFalse();
        flow.Next(answers).Should().BeNull();
    }

    [Test]
    public void A_run_for_IT_takes_the_database_and_the_Price_API_and_refuses_a_name_that_cant_be_one()
    {
        var flow = Flow(Machines.Bare);

        flow.Unattended(new UnattendedRequest(false, false, " Bakeshop ", true, null), out var answers).Should().BeNull();
        answers.Should().Match<SetupAnswers>(given => given.Database == "bakeshop" && given.Api == true);
        flow.Unattended(new UnattendedRequest(false, false, "1st", null, null), out _).Should().Contain("doesn't start with a digit");
        flow.Unattended(new UnattendedRequest(false, false, "postgres", null, null), out _).Should().Contain("PostgreSQL's own");
    }

    [Test]
    public void A_run_for_IT_on_someone_elses_PostgreSQL_needs_its_password_given()
    {
        var flow = Flow(Machines.WithPostgres);

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out _).Should().Contain("--postgres-password");
        flow.Unattended(new UnattendedRequest(false, false, null, null, "se\"cret"), out _).Should().Contain("double quote");
        flow.Unattended(new UnattendedRequest(false, false, null, null, "secret"), out var answers).Should().BeNull();
        answers.PostgresPassword.Should().Be("secret");
    }

    [Test]
    public void A_run_for_IT_updates_asking_nothing_keeps_the_database_installed_and_changes_the_Price_API_on_an_installed_setup()
    {
        var update = Flow(Machines.InstalledWithApi);
        update.Unattended(new UnattendedRequest(false, false, null, null, null), out var answers).Should().BeNull();
        update.Action(answers).Should().Be(SetupAction.Update);
        update.Unattended(new UnattendedRequest(false, false, "tinapayancafe_shop", null, null), out _).Should().BeNull();
        update.Unattended(new UnattendedRequest(false, false, "other", null, null), out _).Should().Contain("which setup keeps");

        var installed = Flow(Machines.SetUpWithApi);
        installed.Unattended(new UnattendedRequest(false, false, null, false, null), out var remove).Should().BeNull();
        installed.Action(remove).Should().Be(SetupAction.RemoveApi);
        installed.Unattended(new UnattendedRequest(false, true, null, true, null), out var repair).Should().BeNull();
        installed.Action(repair).Should().Be(SetupAction.Repair, "it has the Price API already");
    }

    [Test]
    public void A_run_for_IT_refuses_a_switch_this_PCs_setup_cant_do_rather_than_doing_something_else()
    {
        static UnattendedRequest Given(bool repair = false, bool? api = null, bool uninstall = false) => new(uninstall, repair, null, api, null);

        Flow(Machines.InstalledWithApi).Unattended(Given(repair: true), out _).Should().Contain("setup updates it. Leave out --repair");
        Flow(Machines.Bare).Unattended(Given(repair: true), out _).Should().Contain("nothing to repair");
        Flow(Machines.SetUpWithApi, uninstall: true).Unattended(Given(repair: true, uninstall: true), out _).Should().Contain("give one of them");
        Flow(Machines.SetUpWithApi).Unattended(Given(repair: true, api: false), out _).Should().Contain("give --repair or --no-price-api, not both");
        Flow(Machines.Installed).Unattended(Given(api: true), out _).Should().Contain("An update keeps the Price API as it is on this PC (not there)");
        Flow(Machines.InstalledWithApi).Unattended(Given(api: false), out _).Should().Contain("leave out --no-price-api");

        Flow(Machines.InstalledWithApi).Unattended(Given(api: true), out _).Should().BeNull("an update keeps the Price API, as asked");
        Flow(Machines.SetUpWithApi).Unattended(Given(repair: true), out var repair).Should().BeNull();
        Flow(Machines.SetUpWithApi).Action(repair).Should().Be(SetupAction.Repair);
    }

    [Test]
    public void The_database_on_another_PC_asks_its_name_and_the_apps_password_there_and_nothing_of_PostgreSQL_here()
    {
        var flow = Flow(Machines.WithPostgres with { PostgresToolsFolder = @"C:\Program Files\PostgreSQL\19" });
        var answers = new SetupAnswers { Place = DatabasePlace.OtherPc };

        flow.Next(answers).Should().Be(SetupQuestion.OtherPc);
        flow.Next(answers with { Server = "front-pc" }).Should().Be(SetupQuestion.OtherPc, "that's this PC");
        answers = answers with { Server = " Office-PC " };
        flow.Next(answers).Should().Be(SetupQuestion.Database);
        answers = answers with { Database = "tinapayan" };
        flow.Next(answers).Should().Be(SetupQuestion.RolePassword);
        flow.Next(answers with { RolePassword = "typed" }).Should().Be(SetupQuestion.RolePassword, "it's tried before it's taken");
        answers = answers with { RolePassword = "typed", RolePasswordChecked = true };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm, "the Price API and the postgres password are the other PC's");

        flow.Choose(answers, new FakeHost()).Should().Match<InstallChoices>(chosen => chosen.Server == "office-pc" && chosen.Database == "tinapayan"
            && chosen.RolePassword == "typed" && chosen.MoveFrom == null && !chosen.MakesSection && !chosen.Api && !chosen.LetsOtherPcsIn
            && chosen.PasswordSource == PasswordSource.None);
    }

    [Test]
    public void With_no_PostgreSQL_tools_here_the_password_for_another_PC_is_tried_once_theyre_installed()
    {
        var flow = Flow(Machines.Bare);

        flow.Next(new SetupAnswers { Place = DatabasePlace.OtherPc, Server = "office-pc", Database = "tinapayan", RolePassword = "typed" })
            .Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void An_app_on_another_PCs_database_is_updated_there_and_offered_only_a_repair_and_an_uninstall()
    {
        var machine = Machines.Installed with { DatabaseServer = "Office-PC", DatabaseName = "tinapayancafe" };
        var flow = Flow(machine);

        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.UpdateText.Should().Contain("its database (tinapayancafe on Office-PC)").And.Contain("which Office-PC's own setup moved the data into");
        flow.Choose(new SetupAnswers(), new FakeHost()).Should().Match<InstallChoices>(chosen =>
            chosen.Server == "Office-PC" && chosen.Database == "tinapayan" && chosen.MoveFrom == null && !chosen.MakesSection);

        var setUp = Flow(machine with { SetupInstalled = true, InstalledVersion = "1.0.40", DatabaseName = "tinapayan" });
        setUp.ChangeOptions.Should().Equal(SetupAction.Repair, SetupAction.Uninstall);
        setUp.NowText.Should().Be("This PC runs the app on the database tinapayan on Office-PC.");
    }

    [Test]
    public void A_PC_that_held_the_database_is_closed_to_the_others_once_its_app_opens_another_PCs()
    {
        var before = Machines.WithPostgres with { PostgresToolsFolder = @"C:\Program Files\PostgreSQL\19", PostgresPasswordKept = true, LetsOtherPcsIn = true };
        var answers = new SetupAnswers { Place = DatabasePlace.OtherPc, Server = "new-pc", Database = "tinapayan", RolePassword = "typed", RolePasswordChecked = true };
        Flow(before).Choose(answers, new FakeHost()).Should().Match<InstallChoices>(chosen => chosen.KeepsOtherPcsOut && chosen.PasswordSource == PasswordSource.Kept);
        Flow(before with { PostgresPasswordKept = false }).Next(answers).Should().Be(SetupQuestion.PostgresPassword);

        var setUp = Flow(before with { SetupInstalled = true, InstalledVersion = "1.0.40", DatabaseName = "tinapayan", DatabaseServer = "new-pc" });
        setUp.ChangeOptions.Should().Equal(SetupAction.KeepOtherPcsOut, SetupAction.Repair, SetupAction.Uninstall);
        setUp.NowText.Should().Contain("tinapayan on new-pc, and still lets the shop's other PCs open the one here");
        setUp.Unattended(new UnattendedRequest(false, false, null, null, null) { LetsOtherPcsIn = false }, out var closed).Should().BeNull();
        closed.Change.Should().Be(SetupAction.KeepOtherPcsOut);
    }

    [Test]
    public void An_update_where_the_others_open_the_data_asks_for_the_app_to_be_closed_there()
    {
        Flow(Machines.Installed with { LetsOtherPcsIn = true }).UpdateText.Should().EndWith("what's saved there meanwhile could be lost.");
        Flow(Machines.Installed).UpdateText.Should().NotContain("other PCs");
    }

    [Test]
    public void Letting_the_other_PCs_in_or_out_needs_postgres()
    {
        var first = new SetupAnswers { Place = DatabasePlace.ThisPcForOthers, Database = "tinapayan", Api = false };
        Flow(Machines.Bare).Choose(first, new FakeHost()).LetsOtherPcsIn.Should().BeTrue();

        foreach (var action in new[] { SetupAction.LetOtherPcsIn, SetupAction.KeepOtherPcsOut })
        {
            Flow(Machines.SetUp).Next(new SetupAnswers { Change = action }).Should().Be(SetupQuestion.PostgresPassword, action.ToString());
            Flow(Machines.SetUp with { PostgresPasswordKept = true }).Next(new SetupAnswers { Change = action }).Should().Be(SetupQuestion.Confirm, action.ToString());
        }
    }

    [Test]
    public void A_test_copy_lets_no_other_PC_in_as_its_role_is_the_shops()
    {
        var flow = new SetupFlow(Machines.SetUp, uninstall: false, InstallIdentity.ForTest(TestApps.WithApi, "Test"));

        flow.ChangeOptions.Should().Equal(SetupAction.AddApi, SetupAction.Repair, SetupAction.Uninstall);
        new SetupFlow(Machines.Bare, uninstall: false, InstallIdentity.ForTest(TestApps.WithApi, "Test"))
            .Unattended(new UnattendedRequest(false, false, null, null, null) { LetsOtherPcsIn = true }, out _).Should().Contain("leave out --other-pcs");
    }

    [Test]
    public void A_run_for_IT_opens_another_PCs_database_or_lets_the_others_in()
    {
        static UnattendedRequest Given(string? server = null, string? password = null, bool? others = null, bool? api = null, bool repair = false) =>
            new(false, repair, null, api, null) { Server = server, RolePassword = password, LetsOtherPcsIn = others };

        var flow = Flow(Machines.Bare);
        flow.Unattended(Given("Office-PC", "secret"), out var other).Should().BeNull();
        flow.Choose(other, new FakeHost()).Should().Match<InstallChoices>(chosen => chosen.Server == "office-pc" && chosen.RolePassword == "secret");
        flow.Unattended(Given("Office-PC"), out _).Should().Contain("--database-password");
        flow.Unattended(Given(password: "secret"), out _).Should().Contain("--server", "or a database of this PC's own would be made, and nobody told");
        Flow(Machines.Installed with { DatabaseServer = "office-pc" }).Unattended(Given(password: "secret"), out _).Should().Contain("leave out --database-password");
        flow.Unattended(Given("localhost", "secret"), out _).Should().Contain("That's this PC");
        flow.Unattended(Given("office-pc", "secret", api: true), out _).Should().Contain("leave out --price-api");
        flow.Unattended(Given("office-pc", "secret", others: true), out _).Should().Contain("leave out --other-pcs");
        flow.Unattended(Given(others: true), out var shared).Should().BeNull();
        shared.Place.Should().Be(DatabasePlace.ThisPcForOthers);

        var kept = Machines.SetUp with { PostgresPasswordKept = true };
        Flow(kept).Unattended(Given(others: true), out var letIn).Should().BeNull();
        letIn.Change.Should().Be(SetupAction.LetOtherPcsIn);
        Flow(kept with { LetsOtherPcsIn = true }).Unattended(Given(others: false), out var keepOut).Should().BeNull();
        keepOut.Change.Should().Be(SetupAction.KeepOtherPcsOut);
        Flow(kept).Unattended(Given(others: true, repair: true), out _).Should().Contain("one thing at a time");
        Flow(kept).Unattended(Given("office-pc"), out _).Should().Contain("leave out --server");
        Flow(Machines.Installed).Unattended(Given(others: true), out _).Should().Contain("once the update is done");
        Flow(kept with { DatabaseServer = "office-pc" }).Unattended(Given("OFFICE-PC"), out _).Should().BeNull("it's the one installed");
        Flow(kept with { DatabaseServer = "office-pc" }).Unattended(Given(others: true), out _).Should().Contain("The database is on office-pc");
    }

    [Test]
    public void A_run_for_IT_uninstalls_needing_nothing()
    {
        var flow = Flow(Machines.SetUpWithApi, uninstall: true);

        flow.Unattended(new UnattendedRequest(true, false, null, null, null), out var answers).Should().BeNull();
        flow.Action(answers).Should().Be(SetupAction.Uninstall);
    }
}

/// <summary>The PCs setup's tests start from.</summary>
internal static class Machines
{
    public static Machine Bare { get; } = new() { SetupVersion = "1.0.40", Name = "FRONT-PC" };

    public static Machine WithPostgres { get; } = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    /// <summary>The app installed by the MSI, its user set up by Setup-Database.ps1, without the Price API.</summary>
    public static Machine Installed { get; } = WithPostgres with
    {
        AspNetCoreRuntime = false,
        InstalledVersion = "1.0.33",
        DatabaseName = "tinapayancafe_shop",
        RolePasswordKnown = true,
    };

    /// <summary>The same with the Price API, set up by Setup-PriceApi.ps1.</summary>
    public static Machine InstalledWithApi { get; } = Installed with
    {
        AspNetCoreRuntime = true,
        HasApi = true,
        ApiConfigured = true,
    };

    /// <summary>This setup's own version installed by it, without the Price API: setup run again.</summary>
    public static Machine SetUp { get; } = Installed with { SetupInstalled = true, InstalledVersion = "1.0.40" };

    /// <summary>The same with the Price API.</summary>
    public static Machine SetUpWithApi { get; } = InstalledWithApi with { SetupInstalled = true, InstalledVersion = "1.0.40" };
}

/// <summary>This PC as setup asks it: the ports something listens on.</summary>
internal sealed class FakeHost : ISetupHost
{
    public IReadOnlyCollection<int> Taken { get; init; } = [];

    public bool IsPortFree(int port) => !Taken.Contains(port);
}
