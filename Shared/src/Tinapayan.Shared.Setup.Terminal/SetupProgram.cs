using Tinapayan.Shared.Setup.Payloads;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>An app's setup from its command line to its exit code (the repository's docs/adr/0003): the whole of the app's own exe.</summary>
public static class SetupProgram
{
    /// <summary>The setup of an app that opens its database itself.</summary>
    public static Task<int> RunAsync(AppDescription app, string[] args)
    {
        var options = SetupOptions.Parse(app, args, out var problem);
        return RunAsync(options, problem, args, () => new SetupRun(options));
    }

    /// <summary>An app's setup with a command line and a run of its own.</summary>
    public static async Task<int> RunAsync(SetupCommandLine options, string? problem, string[] args, Func<SetupWork> run)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (problem is not null)
        {
            await Console.Error.WriteLineAsync($"{problem}\n\n{options.Usage}");
            return 87;
        }

        if (options.Help)
        {
            Console.WriteLine(options.Usage);
            return ExitCodes.Success;
        }

        if (options.Packing)
        {
            return Pack(options);
        }

        // An uninstall Apps & features runs from setup's own copy, which it then takes away: it runs from a copy elsewhere.
        if (options.Uninstall && !options.FromCopy
            && Environment.ProcessPath!.StartsWith(options.Identity.SetupFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return Lifeline.RunFromCopy(options.Identity, args);
        }

        int code;
        try
        {
            code = await run().RunAsync();
        }
        catch (Exception unexpected)
        {
            Terminal.Problem($"Setup stopped: {unexpected.Message}");
            Terminal.Log(unexpected.ToString());
            Terminal.End($"What it did is in {Terminal.LogFile}. Run setup again: it finishes or puts back what this one left.", failed: true);
            code = ExitCodes.Failed;
        }
        finally
        {
            Terminal.CloseLog();
        }

        if (options.FromCopy)
        {
            Lifeline.RemoveSelfAfterExit();
        }

        if (!options.Unattended && Lifeline.OwnsWindow())
        {
            Console.WriteLine("\nPress Enter to close.");
            Console.ReadLine();
        }

        return code;
    }

    // --pack (Build-Installer's): this exe, as built, with the folders' files appended, written to --out.
    private static int Pack(SetupCommandLine options)
    {
        var parts = new List<(string Part, string Folder)>();
        foreach (var (option, part) in new[] { ("--app", Payload.App), ("--service-files", Payload.Service), ("--scripts", Payload.Scripts), ("--prerequisites", Payload.Prerequisites) })
        {
            if (options.Pack.TryGetValue(option, out var folder) && folder.Length > 0)
            {
                parts.Add((part, folder));
            }
        }

        if (Payload.Missing(options.App, parts) is { } missing)
        {
            Console.Error.WriteLine(missing);
            return ExitCodes.Failed;
        }

        var manifest = Payload.Write(Environment.ProcessPath!, parts, options.Pack.GetValueOrDefault("--version", "1.0.0"), options.Pack["--out"]);
        Console.WriteLine($"Packed {manifest.Files.Count} files into {options.Pack["--out"]}.");
        return ExitCodes.Success;
    }
}
