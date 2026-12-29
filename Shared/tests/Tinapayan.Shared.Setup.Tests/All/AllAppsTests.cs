using AwesomeAssertions;
using Tinapayan.Shared.Setup.All;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Terminal;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Tests.All;

/// <summary>
/// The setup of all the shop's apps (docs/adr/0012): which it has chosen to begin with, what each app's own setup is told,
/// its command line, one exit code for them all, and the list it's built from (installer/apps.json) against the apps' own setups.
/// </summary>
public class AllAppsTests
{
    private static readonly DataPlace Here = new(DatabasePlace.ThisPc);

    private static readonly AppHere Stores = App("TinapayanStores", null);

    private static readonly AppHere Cafe = App("TinapayanCafe", null);

    private static readonly AppHere Till = App("TinapayanTill", null);

    private static AppHere App(string name, string? installed) =>
        new(new AppSetup(new AppListed(name, "coffee", "{code}", ["--here"], ["--for-others"], ["--at", "{pc}"]), "1.0.20", new PayloadFile(AppSetup.Part, $"{name}-Setup-1.0.20.exe", 1, "")), installed);

    [Test]
    public void A_PC_with_none_of_the_apps_has_them_all_chosen()
    {
        new AllAppsFlow([Stores, Cafe, Till]).ChosenFirst.Should().Equal(Stores, Cafe, Till);
    }

    [Test]
    public void A_PC_with_some_has_those_to_update_chosen_and_the_others_offered()
    {
        var older = Stores with { Installed = "1.0.9" };
        var same = Cafe with { Installed = "1.0.20" };
        var newer = App("TinapayanOven", "1.0.21");
        var flow = new AllAppsFlow([older, same, Till, newer]);

        flow.ChosenFirst.Should().Equal(older);
        flow.Offered.Should().Equal([older, same, Till], "a newer one is left alone");
        flow.Apps.Select(app => app.State).Should().Equal(AppState.Older, AppState.Same, AppState.NotInstalled, AppState.Newer);
        newer.Said.Should().Contain("newer than this setup's 1.0.20");
    }

    [Test]
    public void Apps_named_are_taken_in_the_order_theyre_installed_and_one_unknown_or_newer_refused()
    {
        var flow = new AllAppsFlow([Stores, Cafe, App("TinapayanOven", "2.0.0")]);

        flow.Named(["tinapayancafe", "TinapayanStores"], out var chosen).Should().BeNull();
        chosen.Should().Equal(Stores, Cafe);
        flow.Named(["TinapayanBar"], out _).Should().Contain("TinapayanBar").And.Contain("TinapayanStores, TinapayanCafe, TinapayanOven");
        flow.Named(["TinapayanOven"], out _).Should().Contain("leave it out");
    }

    [Test]
    public void Where_the_data_is_is_asked_only_for_an_app_new_to_the_PC_and_told_only_to_it()
    {
        var update = Stores with { Installed = "1.0.9" };
        AllAppsFlow.AsksPlace([update]).Should().BeFalse();
        AllAppsFlow.AsksPlace([update, Cafe]).Should().BeTrue();

        var asks = new AllAppsOptions();
        AllAppsFlow.Arguments(update, Here, asks).Should().Equal("--one-of-several");
        AllAppsFlow.Arguments(Cafe, Here, asks).Should().Equal("--one-of-several", "--here");
        AllAppsFlow.Arguments(Cafe, new DataPlace(DatabasePlace.ThisPcForOthers), asks).Should().Equal("--one-of-several", "--for-others");
        AllAppsFlow.Arguments(Cafe, new DataPlace(DatabasePlace.OtherPc, "office-pc"), asks).Should().Equal("--one-of-several", "--at", "office-pc");
        AllAppsFlow.Arguments(Cafe, Here, new AllAppsOptions { Yes = true, PostgresPassword = "typed", TestInstance = "Test" })
            .Should().Equal("--one-of-several", "--here", "--yes", "--postgres-password", "typed", "--test-instance", "Test");
    }

    [Test]
    [Arguments(new[] { 0, 0 }, ExitCodes.Success)]
    [Arguments(new[] { 3010, 0 }, ExitCodes.RestartNeeded)]
    [Arguments(new[] { 3010, 1602 }, ExitCodes.Cancelled)]
    [Arguments(new[] { 1602, 1603, 0 }, ExitCodes.Failed)]
    [Arguments(new[] { unchecked((int)0xC000013A) }, ExitCodes.Cancelled)]
    [Arguments(new[] { 1618 }, ExitCodes.Failed)]
    public void The_exit_code_is_the_worst_of_theirs(int[] codes, int expected)
    {
        AllAppsFlow.ExitCode([.. codes.Select(code => new AppOutcome(Cafe, code))]).Should().Be(expected);
    }

    [Test]
    public void Its_command_line_is_read_and_what_it_doesnt_take_refused()
    {
        var read = AllAppsOptions.Parse(["--yes", "--apps", "TinapayanCafe, TinapayanTill", "--other-pcs"], out var problem);
        problem.Should().BeNull();
        (read.Yes, read.Place).Should().Be((true, DatabasePlace.ThisPcForOthers));
        read.Apps.Should().Equal("TinapayanCafe", "TinapayanTill");

        AllAppsOptions.Parse(["--uninstall"], out problem);
        problem.Should().Contain("--uninstall");
        AllAppsOptions.Parse(["--apps", "--yes"], out problem);
        problem.Should().Contain("takes a value");
        AllAppsOptions.Parse(["--yes", "--apps", ""], out problem);
        problem.Should().Contain("names none", "an empty one isn't all of them");
        AllAppsOptions.Parse(["--test-instance", "Test", "--other-pcs"], out problem);
        problem.Should().Contain("--this-pc");
        AllAppsOptions.Parse(["--out", "a.exe"], out problem);
        problem.Should().Contain("--setups");
    }

    [Test]
    public void Each_apps_setup_is_found_by_its_name_and_its_version_read_from_it()
    {
        var list = new AppList([Cafe.Setup.App, Till.Setup.App]);
        PayloadFile File(string path) => new(AppSetup.Part, path, 1, "");

        AppSetup.In(new PayloadManifest(1, "1.0.1", [File("TinapayanTill-Setup-1.0.7.exe"), File("apps.json"), File("TinapayanCafe-Setup-1.0.300.exe")]), list)
            .Select(setup => (setup.App.Name, setup.Version)).Should().Equal(("TinapayanCafe", "1.0.300"), ("TinapayanTill", "1.0.7"));
        var missing = () => AppSetup.In(new PayloadManifest(1, "1.0.1", [File("TinapayanTill-Setup-1.0.7.exe")]), list);
        missing.Should().Throw<DamagedSetupException>().WithMessage("*TinapayanCafe*");
    }

    [Test]
    public void The_list_of_the_shops_apps_is_what_their_own_setups_say_and_take()
    {
        var root = Root();
        using var json = File.OpenRead(Path.Combine(root, "installer", AppList.FileName));
        var apps = AppList.Read(json).Apps;

        apps.Select(app => app.Name).Should().BeEquivalentTo(
            Directory.EnumerateDirectories(root).Select(folder => Path.GetFileName(folder)).Where(name => Directory.Exists(Path.Combine(root, name, "installer", $"{name}.Setup"))), "every app with a setup is in it");
        foreach (var app in apps)
        {
            var setup = Path.Combine(root, app.Name, "installer", $"{app.Name}.Setup");
            File.ReadAllText(Path.Combine(setup, $"{app.Name}App.cs")).Should().Contain(app.MsiUpgradeCode);

            // A setup with a command line of its own is tried with what it's told in that app's tests.
            if (!File.Exists(Path.Combine(setup, "SetupOptions.cs")))
            {
                foreach (var place in new[] { Here, new DataPlace(DatabasePlace.ThisPcForOthers), new DataPlace(DatabasePlace.OtherPc, "office-pc") })
                {
                    var read = SetupOptions.Parse(TestApps.Plain, ["--one-of-several", .. app.Switches(place)], out var problem);
                    problem.Should().BeNull();
                    read.OneOfSeveral.Should().BeTrue();
                    new SetupFlow(Flows.Machines.Bare, uninstall: false, read.Identity).Told(read.Request).Place.Should().Be(place.Place);
                }
            }
        }
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "global.json")))
        {
            folder = folder.Parent;
        }

        return folder.FullName;
    }
}
