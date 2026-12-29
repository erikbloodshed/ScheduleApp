namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// Setup's command line as every app's setup takes it (the repository's docs/adr/0003): what IT gives it, and setup's own
/// (--recover, --pack, a test copy's). What an app's setup takes besides is the record's that derives from this one.
/// </summary>
public abstract record SetupCommandLine
{
    /// <summary>The app this setup installs.</summary>
    public required AppDescription App { get; init; }

    public bool Yes { get; init; }

    public bool Uninstall { get; init; }

    public bool Repair { get; init; }

    public string? PostgresPassword { get; init; }

    public string? Layout { get; init; }

    /// <summary>Finish what a setup before this one left (Windows starting, or a window closed mid-install), and stop.</summary>
    public bool Recover { get; init; }

    /// <summary>Run from a copy of itself (in setup's Run folder), so an uninstall can take away setup's own copy.</summary>
    public bool FromCopy { get; init; }

    public string? TestInstance { get; init; }

    /// <summary>A test copy's fault: setup fails at this point (or stops dead, with --crash), to try its rollback for real.</summary>
    public string? FailAt { get; init; }

    public bool Crash { get; init; }

    /// <summary>
    /// Run by the setup of all the shop's apps (the repository's docs/adr/0012), which has asked what to install and where
    /// the data is: an update asks nothing it was told there, a first install only what's left, and the app isn't offered to be opened.
    /// </summary>
    public bool OneOfSeveral { get; init; }

    public bool Help { get; init; }

    /// <summary>Build-Installer's: the parts to append to this exe, and the setup to write.</summary>
    public Dictionary<string, string> Pack { get; } = new(StringComparer.Ordinal);

    public bool Packing => Pack.ContainsKey("--out");

    /// <summary>Nobody's asked anything: IT's runs, the recovery task's.</summary>
    public bool Unattended => Yes || Recover;

    public InstallIdentity Identity => TestInstance is null ? InstallIdentity.Shop(App) : InstallIdentity.ForTest(App, TestInstance);

    /// <summary>The arguments a copy of setup (the recovery task, an uninstall's copy) is given to work on this same install.</summary>
    public IReadOnlyList<string> InstanceArguments => TestInstance is null ? [] : ["--test-instance", TestInstance];

    /// <summary>What setup takes, for --help.</summary>
    public abstract string Usage { get; }

    /// <summary>The app's own switches that take a value.</summary>
    protected virtual IReadOnlyList<string> OwnValued => [];

    /// <summary>With one of the app's own switches given, or null where it isn't one.</summary>
    protected virtual SetupCommandLine? WithOwn(string flag) => null;

    /// <summary>With one of the app's own switches given its value (<see cref="OwnValued"/>).</summary>
    protected virtual SetupCommandLine WithOwn(string flag, string value) => this;

    // Switches on their own, and the ones taking a value: how each sets the options.
    private static readonly Dictionary<string, Func<SetupCommandLine, SetupCommandLine>> Flags = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--yes"] = options => options with { Yes = true },
        ["--quiet"] = options => options with { Yes = true },
        ["/quiet"] = options => options with { Yes = true },
        ["/passive"] = options => options with { Yes = true },
        ["--uninstall"] = options => options with { Uninstall = true },
        ["/uninstall"] = options => options with { Uninstall = true },
        ["--repair"] = options => options with { Repair = true },
        ["/repair"] = options => options with { Repair = true },
        ["--recover"] = options => options with { Recover = true },
        ["--from-copy"] = options => options with { FromCopy = true },
        ["--crash"] = options => options with { Crash = true },
        ["--one-of-several"] = options => options with { OneOfSeveral = true },
        ["--help"] = options => options with { Help = true },
        ["-h"] = options => options with { Help = true },
        ["/?"] = options => options with { Help = true },
        ["-?"] = options => options with { Help = true },
    };

    private static readonly Dictionary<string, Func<SetupCommandLine, string, SetupCommandLine>> Valued = new(StringComparer.OrdinalIgnoreCase)
    {
        ["--postgres-password"] = (options, value) => options with { PostgresPassword = value },
        ["--layout"] = (options, value) => options with { Layout = value },
        ["--test-instance"] = (options, value) => options with { TestInstance = value },
        ["--fail-after"] = (options, value) => options with { FailAt = value },
    };

    private static readonly string[] PackOptions = ["--pack", "--version", "--app", "--service-files", "--scripts", "--prerequisites", "--out"];

    /// <summary>The command line read over <paramref name="options"/>, and what's wrong with it, if anything.</summary>
    public static T Parse<T>(T options, IReadOnlyList<string> args, out string? problem)
        where T : SetupCommandLine
    {
        problem = null;
        SetupCommandLine read = options;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            var value = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
            if (Flags.TryGetValue(arg, out var flag))
            {
                read = flag(read);
            }
            else if (read.WithOwn(arg) is { } own)
            {
                read = own;
            }
            else if (Valued.ContainsKey(arg) || read.OwnValued.Contains(arg, StringComparer.OrdinalIgnoreCase))
            {
                if (value is null)
                {
                    problem = $"{arg} takes a value: {arg} <{arg.TrimStart('-').Replace('-', ' ')}>.";
                    return (T)read;
                }

                read = Valued.TryGetValue(arg, out var valued) ? valued(read, value) : read.WithOwn(arg, value);
                i++;
            }
            else if (PackOptions.Contains(arg, StringComparer.Ordinal))
            {
                read.Pack[arg] = arg == "--pack" ? "" : value ?? "";
                i += arg == "--pack" || value is null ? 0 : 1;
            }
            else
            {
                problem = $"\"{arg}\" isn't something setup takes.";
                return (T)read;
            }
        }

        problem = Problem(read);
        return (T)read;
    }

    private static string? Problem(SetupCommandLine options) =>
        options.FailAt is not null && options.TestInstance is null ? "--fail-after is for a test copy alone (--test-instance)."
        : options.TestInstance is { } name && (name.Length is 0 or > 20 || !name.All(char.IsAsciiLetterOrDigit)) ? "A test copy's name is letters and digits: --test-instance Test."
        : null;
}
