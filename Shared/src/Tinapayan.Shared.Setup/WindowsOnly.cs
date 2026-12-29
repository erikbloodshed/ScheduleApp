// Setup runs on Windows alone: it sets up Windows services, the firewall, the registry and Windows Installer.
[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

// The DLLs setup calls into come from System32 alone, never one planted beside a setup run from Downloads.
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
