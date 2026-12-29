using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Shortcuts (.lnk files), made by the shell's own ShellLink object through COM interfaces generated as setup is built
/// (NativeAOT has no COM of its own): the Start menu's and the Desktop's for every Windows user, as the MSI made them.
/// </summary>
public static partial class ShellLinks
{
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    public static void Save(string path, string target, string workingDirectory, string description)
    {
        StartCom();
        Marshal.ThrowExceptionForHR(CoCreateInstance(ShellLinkClass, IntPtr.Zero, 1, typeof(IShellLinkW).GUID, out var instance));
        try
        {
            var link = (IShellLinkW)Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance);
            link.SetPath(target);
            link.SetWorkingDirectory(workingDirectory);
            link.SetDescription(description);
            link.SetIconLocation(target, 0);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            ((IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    /// <summary>Where a shortcut leads.</summary>
    public static unsafe string Target(string path)
    {
        StartCom();
        Marshal.ThrowExceptionForHR(CoCreateInstance(ShellLinkClass, IntPtr.Zero, 1, typeof(IShellLinkW).GUID, out var instance));
        try
        {
            var link = (IShellLinkW)Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance);
            ((IPersistFile)link).Load(path, 0);
            var buffer = stackalloc char[1024];
            link.GetPath(buffer, 1024, IntPtr.Zero, 0);
            return new string(buffer);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    // COM started on this thread, as the shell's objects need: already started, in this model or another, is as good.
    private static void StartCom()
    {
        const int ChangedMode = unchecked((int)0x80010106);
        var result = CoInitializeEx(IntPtr.Zero, 0);
        if (result < 0 && result != ChangedMode)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(IntPtr reserved, uint concurrencyModel);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, IntPtr outer, uint context, in Guid interfaceId, out IntPtr instance);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("000214F9-0000-0000-C000-000000000046")]
internal unsafe partial interface IShellLinkW
{
    void GetPath(char* file, int size, IntPtr findData, uint flags);

    void GetIDList(out IntPtr idList);

    void SetIDList(IntPtr idList);

    void GetDescription(char* name, int size);

    void SetDescription(string name);

    void GetWorkingDirectory(char* directory, int size);

    void SetWorkingDirectory(string directory);

    void GetArguments(char* arguments, int size);

    void SetArguments(string arguments);

    void GetHotkey(out ushort hotkey);

    void SetHotkey(ushort hotkey);

    void GetShowCmd(out int showCommand);

    void SetShowCmd(int showCommand);

    void GetIconLocation(char* iconPath, int size, out int index);

    void SetIconLocation(string iconPath, int index);

    void SetRelativePath(string relativePath, uint reserved);

    void Resolve(IntPtr window, uint flags);

    void SetPath(string file);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("0000010b-0000-0000-C000-000000000046")]
internal partial interface IPersistFile
{
    void GetClassID(out Guid classId);

    [PreserveSig]
    int IsDirty();

    void Load(string fileName, uint mode);

    void Save(string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);

    void SaveCompleted(string fileName);

    void GetCurFile(out IntPtr fileName);
}

/// <summary>A shortcut made or made again; undone by putting back the one there was, or taking it away.</summary>
public sealed class ShortcutStep(string path, string target, string workingDirectory, string description, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(FileBefore.Capture(context, path)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        ShellLinks.Save(path, target, workingDirectory, description);
        return Task.CompletedTask;
    }
}

/// <summary>A file taken away (a shortcut, on an uninstall); undone by putting back the copy taken before.</summary>
public sealed class RemoveFileStep(string path, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(FileBefore.Capture(context, path)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }
}

/// <summary>How to put a file back: a copy taken now, or, where there's none, its taking away.</summary>
public static class FileBefore
{
    public static UndoAction Capture(TransactionContext context, string path)
    {
        if (!File.Exists(path))
        {
            return new DeleteFileUndo(path);
        }

        var copy = context.NewCopyPath(Path.GetFileName(path));
        File.Copy(path, copy);
        return new RestoreFileUndo(path, copy);
    }
}
