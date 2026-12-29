using System.Runtime.InteropServices;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Setup's copy of itself, which Apps &amp; features runs to change or remove the app and which rolls back an install
/// a power cut stopped: in setup's own folder, for administrators to change and everyone to run. Once the install is
/// kept, the copies of older versions go.
/// </summary>
public sealed class CacheSetupStep(InstallIdentity identity, string version, string setupExe, string title) : ITransactionStep
{
    public string Title => title;

    public static string CachedExe(InstallIdentity identity, string version) => Path.Combine(identity.SetupFolder, version, identity.SetupExe);

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        var folder = Path.GetDirectoryName(cached)!;
        string? copy = null;
        if (File.Exists(cached))
        {
            copy = context.NewCopyPath(identity.SetupExe);
            File.Copy(cached, copy);
        }

        return Task.FromResult(new StepChanges(
            [new DeleteEmptyFolderUndo(folder), new PutBackCachedSetupUndo(cached, copy)],
            [new DeleteOtherCachedSetupsCommit(identity.SetupFolder, version)]));
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        if (!string.Equals(Path.GetFullPath(setupExe), Path.GetFullPath(cached), StringComparison.OrdinalIgnoreCase))
        {
            Folders.Protect(Path.GetDirectoryName(cached)!, usersMayRun: true);
            File.Copy(setupExe, cached, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Setup's copy of itself put back as it was, or taken away where there was none; but left as it is while a setup runs
/// from it (Restart Manager names who holds it), as a recovery started from it, or from Apps &amp; features, does: a
/// program can't overwrite or delete its own exe, and a copy of setup left over does no harm (the next install kept
/// takes other versions' away).
/// </summary>
/// <param name="Copy">The copy in the rollback folder; null when there was no copy of setup there.</param>
public sealed record PutBackCachedSetupUndo(string Path, string? Copy) : UndoAction
{
    public override string Describe() => Copy is null ? $"Took away {Path}" : $"Put {Path} back as it was";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (File.Exists(Path) && FilesInUse.WhoHolds([Path]).Count > 0)
        {
            return Task.CompletedTask;
        }

        if (Copy is null)
        {
            if (File.Exists(Path))
            {
                File.SetAttributes(Path, FileAttributes.Normal);
                File.Delete(Path);
            }
        }
        else if (File.Exists(Copy))
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.Copy(Copy, Path, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Once the install is kept, the copies of setup's other versions go: only the one installed rolls it back.</summary>
public sealed record DeleteOtherCachedSetupsCommit(string SetupFolder, string Version) : CommitAction
{
    public override string Describe() => "Took away setup's copies of other versions";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (Directory.Exists(SetupFolder))
        {
            foreach (var folder in Directory.EnumerateDirectories(SetupFolder).Where(folder => System.Version.TryParse(Path.GetFileName(folder), out _)
                         && !string.Equals(Path.GetFileName(folder), Version, StringComparison.Ordinal)))
            {
                FileOperations.DeleteFolder(folder);
            }
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// An uninstall's last step: setup's copy of itself taken away, but only once the uninstall is kept, as the recovery task
/// runs it until then. Nothing to put back.
/// </summary>
public sealed class RemoveCachedSetupStep(string folder, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(new StepChanges([], [new RemoveCachedSetupCommit(folder)]));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>
/// Setup's copy of itself taken away once an uninstall is kept. What a setup still runs from (the copy Apps &amp; features
/// started, waiting for the uninstall it handed to a copy elsewhere) can't be deleted while it runs, but it can be moved:
/// it goes to a folder for what's leaving, under a name of its own, from which Windows takes it away as it next starts
/// (MoveFileEx, MOVEFILE_DELAY_UNTIL_REBOOT). Its place is free at once, so the same version installed again before then
/// keeps its copy.
/// </summary>
public sealed partial record RemoveCachedSetupCommit(string Folder) : CommitAction
{
    /// <summary>Where what's still running waits for Windows to take it away, beside the versions' folders.</summary>
    public const string LeavingFolder = "Leaving";

    private const uint DelayUntilReboot = 0x4;

    public override string Describe() => $"Took away {Folder}, setup's copy of itself";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Directory.Exists(Folder))
        {
            return Task.CompletedTask;
        }

        var leaving = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(Folder))!, LeavingFolder);
        List<string> moved = [];
        foreach (var file in Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).ToList())
        {
            File.SetAttributes(file, FileAttributes.Normal);
            try
            {
                File.Delete(file);
            }
            catch (Exception inUse) when (inUse is IOException or UnauthorizedAccessException)
            {
                Directory.CreateDirectory(leaving);
                var aside = Path.Combine(leaving, $"{Guid.NewGuid():N}{Path.GetExtension(file)}");
                File.Move(file, aside);
                moved.Add(aside);
            }
        }

        Directory.Delete(Folder, recursive: true);
        foreach (var path in moved.Count == 0 ? [] : moved.Append(leaving))
        {
            if (!MoveFileExW(path, null, DelayUntilReboot))
            {
                throw new IOException($"Couldn't have Windows take away {path} as it next starts (error {Marshal.GetLastPInvokeError()}).");
            }
        }

        return Task.CompletedTask;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MoveFileExW(string existing, string? replacement, uint flags);
}
