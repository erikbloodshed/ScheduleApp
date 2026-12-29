using System.Runtime.InteropServices;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.All;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Terminal;

// The DLLs setup calls into come from System32 alone, never one planted beside a setup run from Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

Console.OutputEncoding = System.Text.Encoding.UTF8;
var options = AllAppsOptions.Parse(args, out var problem);
if (problem is not null)
{
    await Console.Error.WriteLineAsync($"{problem}\n\n{AllAppsOptions.Usage}");
    return 87;
}

if (options.Help)
{
    Console.WriteLine(AllAppsOptions.Usage);
    return ExitCodes.Success;
}

// Build-AllSetup's: this exe, as built, with the list and the apps' setups appended, written to --out.
if (options.Packing)
{
    var manifest = Payload.Write(Environment.ProcessPath!, [(AppSetup.Part, options.Pack["--setups"])], options.Pack["--version"], options.Pack["--out"]);
    Console.WriteLine($"Packed {manifest.Files.Count} files into {options.Pack["--out"]}.");
    return ExitCodes.Success;
}

int code;
try
{
    code = await new AllAppsRun(options).RunAsync();
}
catch (Exception unexpected)
{
    Terminal.Problem($"Setup stopped: {unexpected.Message}");
    Terminal.Log(unexpected.ToString());
    Terminal.End($"What it did is in {Terminal.LogFile}. Run setup again.", failed: true);
    code = ExitCodes.Failed;
}
finally
{
    Terminal.CloseLog();
}

if (!options.Yes && Lifeline.OwnsWindow())
{
    Console.WriteLine("\nPress Enter to close.");
    Console.ReadLine();
}

return code;
