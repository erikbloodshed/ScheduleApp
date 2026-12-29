namespace Tinapayan.Shared.Setup;

/// <summary>How setup starts on a PC, from what's installed there.</summary>
public enum SetupStart
{
    FirstInstall,

    /// <summary>An older the app is installed (by an older setup, or the MSI): it's updated, asking nothing.</summary>
    Update,

    /// <summary>This setup's version is installed by setup: run again, it offers what it can change.</summary>
    Change,
    Uninstall,

    /// <summary>A newer the app is installed: left alone.</summary>
    Newer,

    /// <summary>An older one runs the app's API here on another PC's database, as its MSI could: left alone, as this setup's API reads only its own PC's.</summary>
    ApiAwayFromDatabase,
}

/// <summary>What setup asks next.</summary>
public enum SetupQuestion
{
    /// <summary>Where the shop's database is, on a first install: this PC, for it alone or the shop's others too, or another.</summary>
    Place,

    /// <summary>The name of the PC that holds it, where that's another one.</summary>
    OtherPc,

    /// <summary>The database the app and the app's API open, on a first install.</summary>
    Database,

    /// <summary>Whether this PC runs the app's API, on a first install.</summary>
    Api,

    /// <summary>What to change, on a PC with this setup installed.</summary>
    Change,

    /// <summary>The app's role's password on the other PC that holds the database.</summary>
    RolePassword,

    /// <summary>The postgres account's password, where someone else installed PostgreSQL.</summary>
    PostgresPassword,

    /// <summary>The summary of what setup will do, to go ahead with.</summary>
    Confirm,
}

/// <summary>What was answered so far.</summary>
public sealed record SetupAnswers
{
    public DatabasePlace? Place { get; init; }

    /// <summary>The PC that holds the database, where <see cref="Place"/> is another one.</summary>
    public string? Server { get; init; }

    /// <summary>The app's role's password there.</summary>
    public string? RolePassword { get; init; }

    /// <summary>It was checked against that PC's PostgreSQL, and it let the app in to its data.</summary>
    public bool RolePasswordChecked { get; init; }

    public string? Database { get; init; }

    public bool? Api { get; init; }

    public SetupAction? Change { get; init; }

    public string? PostgresPassword { get; init; }

    /// <summary>The typed postgres password was checked against this PC's PostgreSQL 19, and it let setup in.</summary>
    public bool PostgresPasswordChecked { get; init; }

    public bool Confirmed { get; init; }
}

/// <summary>What a run with nobody to ask was given on its command line, for IT.</summary>
/// <param name="Api">The API's switch (true), its --no- one (false), or neither (null).</param>
public sealed record UnattendedRequest(bool Uninstall, bool Repair, string? Database, bool? Api, string? PostgresPassword)
{
    /// <summary>The PC that holds the database, where it's another one.</summary>
    public string? Server { get; init; }

    /// <summary>The app's role's password on <see cref="Server"/>.</summary>
    public string? RolePassword { get; init; }

    /// <summary>The shop's other PCs let in to this PC's database (true), let in no more (false), or neither (null).</summary>
    public bool? LetsOtherPcsIn { get; init; }
}

/// <summary>
/// What setup asks and decides on a PC (the repository's docs/adr/0003), without the terminal: how it starts from what's installed, what it
/// asks next, what it says, and what's chosen in the end, which <see cref="InstallPlanRules"/> makes a plan of.
/// Tinapayan.Shared.Setup.Terminal asks the questions; a run for IT takes them from its command line.
/// </summary>
public sealed class SetupFlow(Machine machine, bool uninstall, InstallIdentity identity)
{
    public Machine Machine { get; } = machine;

    /// <summary>The install it's about: the app's names on this PC.</summary>
    public InstallIdentity Identity { get; } = identity;

    public SetupStart Start { get; } = uninstall ? SetupStart.Uninstall
        : machine.InstalledVersion is not null && machine.InstalledComparedWithSetup() > 0 ? SetupStart.Newer
        : machine.SetupInstalled && machine.InstalledComparedWithSetup() == 0 ? SetupStart.Change
        : machine is { InstalledVersion: not null, HasApi: true, DatabaseServer: not null } ? SetupStart.ApiAwayFromDatabase
        : machine.InstalledVersion is not null ? SetupStart.Update
        : SetupStart.FirstInstall;

    public SetupAction Action(SetupAnswers answers) => Start switch
    {
        SetupStart.Update => SetupAction.Update,
        SetupStart.Change => answers.Change ?? SetupAction.Repair,
        SetupStart.Uninstall => SetupAction.Uninstall,
        _ => SetupAction.Install,
    };

    /// <summary>Whether the PC runs the app's API once setup is done.</summary>
    public bool ApiAfter(SetupAnswers answers) =>
        SetupPlanRules.ApiAfter(Machine, Action(answers), answers.Api ?? false);

    /// <summary>
    /// The PC whose database the app opens once setup is done, or null when it's this one's: the one named on a first
    /// install, else the one installed, as it was written.
    /// </summary>
    public string? ServerAfter(SetupAnswers answers) =>
        Start != SetupStart.FirstInstall ? Machine.DatabaseServer
        : answers is { Place: DatabasePlace.OtherPc, Server: { } typed } ? OtherPcRules.Clean(typed)
        : null;

    /// <summary>Whether this PC's database is opened to the shop's other PCs by this run: by an update too, where the app's script did it before setup.</summary>
    private bool LetsOtherPcsIn(SetupAnswers answers) =>
        Action(answers) == SetupAction.LetOtherPcsIn || (Start == SetupStart.FirstInstall && answers.Place == DatabasePlace.ThisPcForOthers)
        || (Start == SetupStart.Update && Identity.IsShop && Machine is { DatabaseServer: null, LetsOtherPcsInByScript: true });

    /// <summary>Whether the other PCs, let in before, are kept out by this run: on a first install too, as the app was uninstalled, and may open another PC's database now.</summary>
    private bool KeepsOtherPcsOut(SetupAnswers answers) =>
        Action(answers) == SetupAction.KeepOtherPcsOut
        || (Start == SetupStart.FirstInstall && answers.Place is DatabasePlace.ThisPc or DatabasePlace.OtherPc && CanKeepOtherPcsOut);

    private SetupWants Wants(SetupAnswers answers) =>
        new(ApiAfter(answers), MakesSection(answers), UsesOtherPc(answers), LetsOtherPcsIn(answers) || KeepsOtherPcsOut(answers));

    private bool UsesOtherPc(SetupAnswers answers) => ServerAfter(answers) is not null || (Start == SetupStart.FirstInstall && answers.Place == DatabasePlace.OtherPc);

    /// <summary>Why the PC's name typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public string? OtherPcProblem(SetupAnswers answers) =>
        answers.Server is { } typed ? OtherPcRules.Problem(OtherPcRules.Clean(typed), [Machine.Name, .. Machine.OtherNames]) : null;

    /// <summary>The database the app and the app's API open once setup is done: the one chosen on a first install, else the one installed.</summary>
    public string DatabaseAfter(SetupAnswers answers) =>
        Start != SetupStart.FirstInstall ? SharedInPlaceOfEarlier(InstalledDatabase)
        : answers.Database is { } typed ? SetupPlanRules.CleanDatabaseName(typed)
        : DefaultDatabase;

    // The database the app had to itself is left for the one the shop's apps share, its data moved in; any other name is
    // one the shop chose, and stays.
    private string SharedInPlaceOfEarlier(string database) => database == Identity.EarlierDatabase ? Identity.Database : database;

    // Whether the database, or the app's section in it, is to be made.
    private bool MakesSection(SetupAnswers answers) => !UsesOtherPc(answers) && SetupPlanRules.MakesSection(Machine, Action(answers), Identity, DatabaseAfter(answers));

    /// <summary>Why the database's name typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public string? DatabaseProblem(SetupAnswers answers) =>
        answers.Database is { } typed ? DatabaseProblem(SetupPlanRules.CleanDatabaseName(typed)) : null;

    private string? DatabaseProblem(string database) =>
        database == Identity.EarlierDatabase
            ? $"{database} is the database {Identity.AppName} had to itself: setup moves what's in it into {Identity.Database}, which the shop's apps share. Choose {Identity.Database}, or another name."
            : SetupPlanRules.DatabaseNameProblem(Identity.App, database);

    /// <summary>Why the postgres password typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public static string? PostgresPasswordProblem(SetupAnswers answers) =>
        answers.PostgresPassword is { } typed ? PostgresInstallRules.PasswordProblem(typed) : null;

    /// <summary>The database a first install offers: the one installed here before, if any, or the app's own.</summary>
    public string DefaultDatabase => Machine.DatabaseName is { Length: > 0 } before ? SharedInPlaceOfEarlier(before) : Identity.Database;

    // An install whose database's name nothing recorded had the app's own.
    private string InstalledDatabase => Machine.DatabaseName is { Length: > 0 } installed ? installed : Identity.EarlierDatabase ?? Identity.Database;

    public SetupNeeds Needs(SetupAnswers answers) => SetupPlanRules.Needs(Machine, Action(answers), Wants(answers));

    /// <summary>What setup run again offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
    [
        .. Machine.DatabaseServer is not null || !Identity.OffersApi ? Array.Empty<SetupAction>() : [Machine.HasApi ? SetupAction.RemoveApi : SetupAction.AddApi],
        .. CanKeepOtherPcsOut ? [SetupAction.KeepOtherPcsOut] : CanLetOtherPcsIn ? [SetupAction.LetOtherPcsIn] : Array.Empty<SetupAction>(),
        SetupAction.Repair,
        SetupAction.Uninstall,
    ];

    // Only the PC that holds the database opens it, and only the shop's install: a test copy's role is the shop's own.
    private bool CanLetOtherPcsIn => Identity.IsShop && Machine is { DatabaseServer: null, PostgresInstalled: true, LetsOtherPcsIn: false };

    // A PC that let them in closes it whatever its app opens now: the data it had before would still be theirs to save in.
    private bool CanKeepOtherPcsOut => Identity.IsShop && Machine is { PostgresInstalled: true, LetsOtherPcsIn: true };

    /// <summary>Setup asks for the postgres password: someone else installed PostgreSQL here, and there's a role to make (the repository's docs/adr/0003).</summary>
    public bool AsksPostgresPassword(SetupAnswers answers) => Needs(answers).AsksPassword;

    /// <summary>What's to be asked next, or null when setup has all it needs, or it does nothing here (<see cref="Refusal"/>).</summary>
    public SetupQuestion? Next(SetupAnswers answers)
    {
        if (Refusal is not null)
        {
            return null;
        }

        if (Start == SetupStart.FirstInstall && FirstInstalls(answers) is { } first)
        {
            return first;
        }

        if (Start == SetupStart.Change && answers.Change is null)
        {
            return SetupQuestion.Change;
        }

        if (AsksPostgresPassword(answers)
            && (answers.PostgresPassword is not { Length: > 0 } || PostgresPasswordProblem(answers) is not null
                || (Needs(answers).Password == PasswordSource.Ask && !answers.PostgresPasswordChecked)))
        {
            return SetupQuestion.PostgresPassword;
        }

        return answers.Confirmed ? null : SetupQuestion.Confirm;
    }

    // What only a first install asks, or null once it's answered.
    private SetupQuestion? FirstInstalls(SetupAnswers answers) =>
        answers.Place is null ? SetupQuestion.Place
        : answers.Place == DatabasePlace.OtherPc && (answers.Server is null || OtherPcProblem(answers) is not null) ? SetupQuestion.OtherPc
        : answers.Database is null || DatabaseProblem(answers) is not null ? SetupQuestion.Database
        : answers.Place == DatabasePlace.OtherPc
            ? answers.RolePassword is not { Length: > 0 } || !(answers.RolePasswordChecked || Needs(answers).PostgreSqlTools) ? SetupQuestion.RolePassword : null
        : Identity.OffersApi && answers.Api is null ? SetupQuestion.Api
        : null;

    // The database as it's said: its name, and the PC it's on where that's another.
    private string InstalledDatabaseText => Machine.DatabaseServer is { } server ? $"{InstalledDatabase} on {server}" : InstalledDatabase;

    public string UpdateText => Machine.InstalledComparedWithSetup() == 0
        ? $"{Identity.AppName} {Machine.SetupVersion} is installed on this PC. Setup puts it back as this setup has it, keeping its settings." + MoveText
        : $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC. Setup updates it to {Machine.SetupVersion}, keeping its settings, "
          + $"its database ({InstalledDatabaseText})" + (Machine.HasApi ? $" and the {Identity.ApiTitle}." : ".") + MoveText + CloseText;

    // Said only where the app may be open on another PC, on the data setup is about to change.
    private string CloseText => Machine is { LetsOtherPcsIn: true, DatabaseServer: null }
        ? $" Close {Identity.AppName} on the shop's other PCs first: what's saved there meanwhile could be lost."
        : "";

    // Said only where an update moves the data.
    private string MoveText => InstalledDatabase != Identity.EarlierDatabase ? ""
        : Machine.DatabaseServer is { } server
            ? $" The app opens {Identity.Database} there from now on, the one database the shop's apps share, which {server}'s own setup moved the data into."
        : $" The data moves into {Identity.Database}, the one database the shop's apps share, each in its own section; {InstalledDatabase} is kept as it is, read-only.";

    /// <summary>Why setup leaves what's installed alone, or null where it has something to do.</summary>
    public string? Refusal => Start switch
    {
        SetupStart.Newer => $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.",
        SetupStart.ApiAwayFromDatabase => $"This PC runs the {Identity.ApiTitle} on {Machine.DatabaseServer}'s database. It now runs only on the PC that holds the data: run this setup on {Machine.DatabaseServer} and add the {Identity.ApiTitle} there, "
            + $"then uninstall {Identity.AppName} here in Settings > Apps and run this setup again, answering that another PC holds the data. The shop's other apps then read the {Identity.App.Api?.Serves} from {Machine.DatabaseServer}, with the key its setup shows.",
        _ => null,
    };

    public string NowText => $"This PC runs the app on the database {InstalledDatabaseText}"
        + (!Machine.LetsOtherPcsIn ? "" : Machine.DatabaseServer is null ? ", which the shop's other PCs open too" : ", and still lets the shop's other PCs open the one here")
        + (Machine.HasApi ? $", and the {Identity.ApiTitle} for the shop's other apps." : ".");

    /// <summary>What a choice of setup run again is called, and what it does.</summary>
    public (string Title, string Detail) Describe(SetupAction action) => action switch
    {
        SetupAction.AddApi => ($"Add the {Identity.ApiTitle}", $"The shop's other apps on its other PCs read the {Identity.App.Api?.Serves} from this PC."),
        SetupAction.RemoveApi => ($"Remove the {Identity.ApiTitle}", $"The shop's other apps stop reading the {Identity.App.Api?.Serves} from this PC; the app and its data stay."),
        SetupAction.LetOtherPcsIn => ("Let the shop's other PCs use its database", $"{Identity.AppName} on them opens the data on this PC, over the shop's network, encrypted."),
        SetupAction.KeepOtherPcsOut => ("Stop the shop's other PCs using this PC's database", $"{Identity.AppName} on them can't open the data until they're let in again."),
        SetupAction.Repair => ("Repair", $"Every file of {Identity.AppName} put back as installed, its settings kept."),
        SetupAction.Uninstall => ("Uninstall", $"{Identity.AppName} goes. PostgreSQL, .NET, the database and the backups stay."),
        _ => (action.ToString(), ""),
    };

    /// <summary>
    /// What's answered already where the setup of all the shop's apps runs this one (the repository's docs/adr/0012): on a first install
    /// where the data is, in the database the apps share unless one was named; an update, gone ahead with there.
    /// </summary>
    public SetupAnswers Told(UnattendedRequest request)
    {
        if (Start != SetupStart.FirstInstall)
        {
            return new SetupAnswers { Confirmed = Start == SetupStart.Update };
        }

        DatabasePlace? place = request.Server is { Length: > 0 } ? DatabasePlace.OtherPc
            : request.LetsOtherPcsIn is not { } letsIn ? null
            : letsIn && Identity.IsShop ? DatabasePlace.ThisPcForOthers
            : DatabasePlace.ThisPc;
        return place is null ? new SetupAnswers() : new SetupAnswers { Place = place, Server = request.Server, Database = request.Database ?? DefaultDatabase };
    }

    /// <summary>
    /// A run with nobody to ask (the repository's docs/adr/0003): what the questions would have asked comes from the command line, or from
    /// what's installed. Whatever it lacks stops it before anything changes, saying which (setup ends with 1603).
    /// </summary>
    public string? Unattended(UnattendedRequest request, out SetupAnswers answers)
    {
        answers = new SetupAnswers { Confirmed = true };
        if ((Refusal ?? Problem(request)) is { } refused)
        {
            return refused;
        }

        // The database: a first install's own, or the one installed, which only the app's Settings → Databases changes.
        if (request.Database is { Length: > 0 } named)
        {
            var database = SetupPlanRules.CleanDatabaseName(named);
            var isInstalled = Start != SetupStart.FirstInstall && (database == InstalledDatabase || database == SharedInPlaceOfEarlier(InstalledDatabase));
            if (!isInstalled && DatabaseProblem(database) is { } problem)
            {
                return $"--database {named}: {problem}";
            }

            if (Start != SetupStart.FirstInstall && !isInstalled)
            {
                return $"{Identity.AppName} is installed on the database {InstalledDatabase}, which setup keeps: leave out --database, or give that one.";
            }

            answers = answers with { Database = database };
        }

        if (AnotherPc(request, ref answers) is { } unplaced)
        {
            return unplaced;
        }

        // What to do: a repair, the app's API added or taken off on a PC with this setup, an update, or a first install.
        if (Start == SetupStart.Change)
        {
            answers = answers with
            {
                Change = request.Api is { } wanted && wanted != Machine.HasApi ? wanted ? SetupAction.AddApi : SetupAction.RemoveApi
                    : request.LetsOtherPcsIn is { } letIn && letIn != Machine.LetsOtherPcsIn ? letIn ? SetupAction.LetOtherPcsIn : SetupAction.KeepOtherPcsOut
                    : SetupAction.Repair,
            };
        }
        else if (Start == SetupStart.FirstInstall)
        {
            answers = answers with { Database = answers.Database ?? DefaultDatabase, Api = request.Api ?? false };
        }

        if (AsksPostgresPassword(answers))
        {
            if (request.PostgresPassword is not { Length: > 0 } password)
            {
                return "PostgreSQL 19 was installed on this PC by someone else: give its postgres account's password, --postgres-password.";
            }

            if (PostgresInstallRules.PasswordProblem(password) is { } problem)
            {
                return problem;
            }

            answers = answers with { PostgresPassword = password };
        }

        return null;
    }

    // Where the database is, as IT gives it: only a first install is told. --server is the PC that holds it, whose own setup let
    // the others in and has the app's role's password.
    private string? AnotherPc(UnattendedRequest request, ref SetupAnswers answers)
    {
        if (request.RolePassword is { Length: > 0 } && (Start != SetupStart.FirstInstall || request.Server is not { Length: > 0 }))
        {
            return Start == SetupStart.FirstInstall
                ? "--database-password is for a database on another PC: give that PC's name with it, --server, or leave it out."
                : $"{Identity.AppName} keeps the password it has, and asks for another as it opens where it needs one: leave out --database-password.";
        }

        if (Start != SetupStart.FirstInstall)
        {
            return request.Server is { Length: > 0 } given && OtherPcRules.Clean(given) != OtherPcRules.Clean(Machine.DatabaseServer ?? Machine.Name)
                ? $"{Identity.AppName} is installed on the database {InstalledDatabaseText}, which setup keeps: leave out --server. To open another PC's, uninstall it first."
                : null;
        }

        if (request.Server is not { Length: > 0 } server)
        {
            answers = answers with { Place = request.LetsOtherPcsIn ?? (Identity.IsShop && Machine.LetsOtherPcsIn) ? DatabasePlace.ThisPcForOthers : DatabasePlace.ThisPc };
            return null;
        }

        answers = answers with { Place = DatabasePlace.OtherPc, Server = server, RolePassword = request.RolePassword };
        return OtherPcProblem(answers) is { } problem ? $"--server {server}: {problem}"
            : request.Api == true ? $"The {Identity.ApiTitle} runs on the PC that holds the database, {server}: leave out --{Identity.App.Api?.Switch}."
            : request.LetsOtherPcsIn == true ? $"{server} holds the database, so only its own setup lets the shop's other PCs in: leave out --other-pcs."
            : request.RolePassword is not { Length: > 0 } ? $"Give {Identity.AppName}'s password for the database on {server}, --database-password: its setup shows it there."
            : null;
    }

    // A switch this PC's setup can't do, refused rather than left out: IT's run would otherwise end well, having done
    // something else. --repair is for this setup's version installed; an update keeps the app's API as it is.
    private string? Problem(UnattendedRequest request)
    {
        var switchText = $"--{(request.Api == true ? "" : "no-")}{Identity.App.Api?.Switch}";
        var changesApi = request.Api is { } wanted && wanted != Machine.HasApi;
        var othersText = $"--{(request.LetsOtherPcsIn == true ? "" : "no-")}other-pcs";
        var changesOthers = request.LetsOtherPcsIn is { } letIn && letIn != Machine.LetsOtherPcsIn;
        return Start switch
        {
            SetupStart.Uninstall when request.Repair => "--repair and --uninstall: give one of them.",
            SetupStart.Update when request.Repair =>
                $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC, older than this setup's {Machine.SetupVersion}: setup updates it. Leave out --repair.",
            SetupStart.FirstInstall when request.LetsOtherPcsIn == true && !Identity.IsShop =>
                $"A test copy signs in as the shop's own role, so it lets no other PC in: leave out {othersText}.",
            SetupStart.FirstInstall when request.Repair => $"{Identity.AppName} isn't installed on this PC, so there's nothing to repair: leave out --repair.",
            SetupStart.Change when request.Repair && changesApi =>
                $"--repair puts {Identity.AppName} back as it is, {(Machine.HasApi ? "with" : "without")} the {Identity.ApiTitle}: give --repair or {switchText}, not both.",
            SetupStart.Update when changesApi =>
                $"An update keeps the {Identity.ApiTitle} as it is on this PC ({(Machine.HasApi ? "there" : "not there")}): leave out {switchText}, and run setup again with it once the update is done.",
            SetupStart.Change or SetupStart.Update when Machine.DatabaseServer is { } server && (request.Api == true || (changesOthers && request.LetsOtherPcsIn == true)) =>
                $"The database is on {server}, whose own setup does that: leave out {(request.Api == true ? switchText : othersText)}.",
            SetupStart.Change when changesOthers && (request.Repair || changesApi) =>
                $"Setup changes one thing at a time: give {othersText} on its own.",
            SetupStart.Change when changesOthers && !(CanLetOtherPcsIn || CanKeepOtherPcsOut) => $"PostgreSQL 19 isn't this install's to open to the shop's other PCs: leave out {othersText}.",
            SetupStart.Update when changesOthers =>
                $"An update leaves who opens the database as it is: leave out {othersText}, and run setup again with it once the update is done.",
            _ => null,
        };
    }

    /// <summary>
    /// What's chosen in the end, for the plan: the database, the app's API or not, the postgres password (made here where
    /// setup installs PostgreSQL), and whether PostgreSQL's port is free for it.
    /// </summary>
    public InstallChoices Choose(SetupAnswers answers, ISetupHost host)
    {
        var action = Action(answers);
        var needs = Needs(answers);
        var installsPostgres = SetupPlanRules.InstallsPrerequisite(needs, action, SetupPackages.PostgreSql);
        var database = DatabaseAfter(answers);
        var server = ServerAfter(answers);
        return new InstallChoices
        {
            Database = database,
            Server = server,
            RolePassword = server is null ? null : answers.RolePassword,
            LetsOtherPcsIn = LetsOtherPcsIn(answers),
            KeepsOtherPcsOut = KeepsOtherPcsOut(answers),

            // Another PC's data is moved by that PC's setup, never from here.
            MoveFrom = server is null && Identity.IsShared(database) ? Identity.EarlierDatabase : null,
            MakesSection = MakesSection(answers),
            Api = ApiAfter(answers),
            PasswordSource = needs.Password,
            PostgresPassword = needs.Password switch
            {
                PasswordSource.Generate when installsPostgres => PasswordGenerator.New(),
                PasswordSource.Ask or PasswordSource.AskUnchecked => answers.PostgresPassword,
                _ => null,
            },
            PostgresPortTaken = installsPostgres && !host.IsPortFree(PostgresPortRules.Default),
        };
    }
}
