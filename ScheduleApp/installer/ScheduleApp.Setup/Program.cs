using System.Runtime.InteropServices;
using Tinapayan.Shared.Setup.Terminal;
using ScheduleApp.Setup;

// The DLLs setup calls into come from System32 alone, never one planted beside a setup run from Downloads.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

var options = SetupOptions.Parse(args, out var problem);
return await SetupProgram.RunAsync(options, problem, args, () => new SetupRun(options));
