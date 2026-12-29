using System.Runtime.InteropServices;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// What holds files open, by Windows' Restart Manager (as Windows Installer asks it): the app open on this PC, in any
/// Windows user's session, holds its folder, which then can't be swapped for the new version. Setup names them, and asks
/// for them to be closed, before it changes anything.
/// </summary>
public static partial class FilesInUse
{
    private const int ErrorMoreData = 234;

    /// <summary>The programs holding any of the files, by the names Windows shows for them; none when nothing does.</summary>
    public static unsafe IReadOnlyList<string> WhoHolds(IReadOnlyList<string> files)
    {
        if (files.Count == 0)
        {
            return [];
        }

        var key = stackalloc char[33];
        if (RmStartSession(out var session, 0, key) != 0)
        {
            return [];
        }

        try
        {
            if (RmRegisterResources(session, (uint)files.Count, [.. files], 0, IntPtr.Zero, 0, null) != 0)
            {
                return [];
            }

            uint count = 0;
            uint needed;
            var result = RmGetList(session, out needed, ref count, null, out _);
            if (result != ErrorMoreData || needed == 0)
            {
                return [];
            }

            var found = new ProcessInfo[needed];
            count = needed;
            fixed (ProcessInfo* list = found)
            {
                if (RmGetList(session, out _, ref count, list, out _) != 0)
                {
                    return [];
                }

                var names = new List<string>();
                for (var i = 0; i < count; i++)
                {
                    var name = new string(list[i].AppName);
                    names.Add(name.Length > 0 ? name : $"process {list[i].Process.ProcessId}");
                }

                return [.. names.Distinct(StringComparer.OrdinalIgnoreCase)];
            }
        }
        finally
        {
            _ = RmEndSession(session);
        }
    }

    // RM_UNIQUE_PROCESS: its start time a FILETIME, two DWORDs, so 12 bytes on a 4-byte boundary (a long would be
    // aligned to 8, and every record read 4 bytes off: the first name missing its first two letters, the rest garbage).
    [StructLayout(LayoutKind.Sequential)]
    private struct UniqueProcess
    {
        public uint ProcessId;
        public uint StartTimeLow;
        public uint StartTimeHigh;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ProcessInfo
    {
        public UniqueProcess Process;
        public fixed char AppName[256];
        public fixed char ServiceShortName[64];
        public int ApplicationType;
        public uint AppStatus;
        public uint TSSessionId;
        public int Restartable;
    }

    [LibraryImport("rstrtmgr.dll")]
    private static unsafe partial int RmStartSession(out uint session, uint flags, char* sessionKey);

    [LibraryImport("rstrtmgr.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int RmRegisterResources(uint session, uint fileCount, string[] files, uint applicationCount, IntPtr applications,
        uint serviceCount, string[]? services);

    [LibraryImport("rstrtmgr.dll")]
    private static unsafe partial int RmGetList(uint session, out uint needed, ref uint count, ProcessInfo* list, out uint rebootReasons);

    [LibraryImport("rstrtmgr.dll")]
    private static partial int RmEndSession(uint session);
}
