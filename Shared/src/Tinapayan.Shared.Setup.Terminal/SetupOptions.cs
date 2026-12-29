namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>The command line of an app that opens its database itself: the database's name, and its API's switch if it has one.</summary>
internal sealed record SetupOptions : SetupCommandLine
{
    /// <summary>--database: the database a first install gives the app and the app's API.</summary>
    public string? Database { get; init; }

    /// <summary>The API's switch, --recipe-api say (true), or its --no- one (false); neither, null.</summary>
    public bool? Api { get; init; }

    /// <summary>--server: the PC that holds the database, where it's another one.</summary>
    public string? Server { get; init; }

    /// <summary>--database-password: the app's role's password there.</summary>
    public string? RolePassword { get; init; }

    /// <summary>--other-pcs: this PC's database opened to the shop's other PCs (true); --no-other-pcs, closed to them (false).</summary>
    public bool? LetsOtherPcsIn { get; init; }

    public UnattendedRequest Request =>
        new(Uninstall, Repair, Database, Api, PostgresPassword) { Server = Server, RolePassword = RolePassword, LetsOtherPcsIn = LetsOtherPcsIn };

    public override string Usage => UsageOf(App);

    /// <summary>What setup takes, for --help: the API's part only for an app with one.</summary>
    public static string UsageOf(AppDescription app)
    {
        var exe = $"{app.Name}-Setup.exe";
        var gap = new string(' ', 47);
        var api = app.Api is { } described ? $" [--{described.Switch} | --no-{described.Switch}]" : "";
        var lines = new List<string>
        {
            $"{exe,-46} Install, update, or change {app.Name} on this PC, asking as it goes.",
            $"{exe} --yes [--database <name>]{api}",
            $"{gap}Install or update, asking nothing: a first install's database",
            $"{gap}({app.Database} if none is given){(app.Api is null ? "." : $", and whether this PC runs the {app.Api.Title}.")}",
            $"{"  --postgres-password <password>",-46} Where someone else installed PostgreSQL 19 and no setup kept its password.",
            $"{"  --other-pcs",-46} Let {app.Name} on the shop's other PCs open this PC's database.",
            $"{"  --server <pc> --database-password <password>",-46} Open the database on another PC, where {app.Name} is set up already.",
            $"{exe} --other-pcs | --no-other-pcs --yes",
            $"{gap}Let the shop's other PCs in to this PC's database, or no more.",
        };
        if (app.Api is { } offered)
        {
            lines.Add($"{exe} --{offered.Switch} | --no-{offered.Switch} --yes");
            lines.Add($"{gap}Add the {offered.Title} to this PC, or take it off.");
        }

        lines.AddRange(
        [
            $"{exe} --repair | --uninstall [--yes]",
            $"{exe + " --layout <folder>",-46} Copy setup and every prerequisite into a folder, for a PC with no internet.",
            "Exit codes: 0 done, 3010 done and Windows wants a restart, 1602 cancelled, 1603 failed (and put back as it was).",
            $@"The log of each run is in %ProgramData%\{app.Name}\Setup\Logs.",
        ]);
        return string.Join('\n', lines);
    }

    public static SetupOptions Parse(AppDescription app, IReadOnlyList<string> args, out string? problem) =>
        Parse(new SetupOptions { App = app }, args, out problem);

    protected override IReadOnlyList<string> OwnValued => ["--database", "--server", "--database-password"];

    protected override SetupCommandLine? WithOwn(string flag) =>
        flag.Equals("--other-pcs", StringComparison.OrdinalIgnoreCase) ? this with { LetsOtherPcsIn = true }
        : flag.Equals("--no-other-pcs", StringComparison.OrdinalIgnoreCase) ? this with { LetsOtherPcsIn = false }
        : App.Api is { } api && ApiSwitch(api, flag) is { } wanted ? this with { Api = wanted }
        : null;

    protected override SetupCommandLine WithOwn(string flag, string value) => flag.ToLowerInvariant() switch
    {
        "--server" => this with { Server = value },
        "--database-password" => this with { RolePassword = value },
        _ => this with { Database = value },
    };

    private static bool? ApiSwitch(ApiDescription api, string arg) =>
        string.Equals(arg, $"--{api.Switch}", StringComparison.OrdinalIgnoreCase) ? true
        : string.Equals(arg, $"--no-{api.Switch}", StringComparison.OrdinalIgnoreCase) ? false
        : null;
}
