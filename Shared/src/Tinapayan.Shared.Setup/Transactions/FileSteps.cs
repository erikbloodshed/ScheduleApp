using System.Globalization;
using System.Security.Cryptography;

namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>A file setup puts in place: where it goes in the install, its size and SHA-256, and how to read it.</summary>
public sealed record SourceFile(string RelativePath, long Length, string Sha256, Func<Stream> Open);

/// <summary>The files of a version of the app: setup's payload, or a folder (in tests).</summary>
public interface IFileSource
{
    IReadOnlyList<SourceFile> Files { get; }
}

/// <summary>The files in a folder, with their hashes worked out as it's read.</summary>
public sealed class FolderSource(string folder) : IFileSource
{
    public IReadOnlyList<SourceFile> Files { get; } =
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(path =>
        {
            using var file = File.OpenRead(path);
            var hash = Convert.ToHexString(SHA256.HashData(file));
            return new SourceFile(Path.GetRelativePath(folder, path), file.Length, hash, () => File.OpenRead(path));
        }),
    ];
}

/// <summary>A file of setup's own didn't come out as it went in: the setup file is damaged, and nothing was installed from it.</summary>
public sealed class DamagedSetupException(string message) : Exception(message);

/// <summary>
/// The new version written beside the installed one (Program Files\&lt;app&gt;.new), every file checked against its
/// SHA-256 as it's written, before anything installed is touched. Undone by taking it away.
/// </summary>
public sealed class StageFilesStep(IFileSource source, string staged, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new DeleteFolderUndo(staged)));

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        // One left by a setup that stopped before it was cleaned up is setup's own: taken away first.
        FileOperations.DeleteFolder(staged);
        Directory.CreateDirectory(staged);
        var files = source.Files;
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[i];
            context.Faults.At($"stage {file.RelativePath}");
            var target = Path.Combine(staged, file.RelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var from = file.Open())
            await using (var to = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                    await to.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                }
            }

            if (!string.Equals(Convert.ToHexString(hash.GetHashAndReset()), file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new DamagedSetupException($"{file.RelativePath} didn't come out of setup as it went in: the setup file is damaged. Download it again.");
            }

            if ((i + 1) % 50 == 0 || i + 1 == files.Count)
            {
                detail?.Report(string.Format(CultureInfo.InvariantCulture, "{0:N0} of {1:N0} files", i + 1, files.Count));
            }
        }
    }
}

/// <summary>
/// The staged version swapped in for the installed one by two renames on the same disk: the installed one set aside (kept
/// until the install is done), the staged one renamed into its place. Undone by renaming the set-aside one back.
/// </summary>
public sealed class SwapFolderStep(string target, string staged, string aside, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        // One set aside already was left by an install that was done but whose cleanup failed (its version from before,
        // setup's own). It goes before the undo is recorded, as the undo takes any folder there for the one this step set
        // aside, and would put that older version in the installed one's place.
        FileOperations.DeleteFolder(aside);
        return Task.FromResult(new StepChanges([new SwapBackUndo(target, aside, Directory.Exists(target))], [new DeleteFolderCommit(aside)]));
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (Directory.Exists(target))
        {
            context.Faults.At("swap aside");
            FileOperations.MoveFolder(target, aside, context.RetryDelays);
        }

        context.Faults.At("swap in");
        FileOperations.MoveFolder(staged, target, context.RetryDelays);
        return Task.CompletedTask;
    }
}

/// <summary>The installed folder set aside, for an uninstall: dropped once it's done, renamed back if it isn't.</summary>
public sealed class RemoveFolderStep(string target, string aside, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        // A leftover set aside goes first, as SwapFolderStep's does.
        FileOperations.DeleteFolder(aside);
        return Task.FromResult(new StepChanges([new SwapBackUndo(target, aside, Directory.Exists(target))], [new DeleteFolderCommit(aside)]));
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (Directory.Exists(target))
        {
            context.Faults.At("remove aside");
            FileOperations.MoveFolder(target, aside, context.RetryDelays);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A file written whole (installation.ini and the like), through a file beside it renamed over it. Undone by putting back
/// the copy taken before, or by taking it away where there was none.
/// </summary>
public sealed class WriteFileStep(string path, byte[] content, string title) : ITransactionStep
{
    public string Title => title;

    private string Beside => path + ".setup";

    // Put back last first: the file, the file beside it (should the step have stopped between writing it and renaming
    // it), then the folders it made to put them in.
    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        List<UndoAction> undo = [];
        if (FolderMade(Path.GetDirectoryName(path)!) is { } made)
        {
            undo.Add(new DeleteEmptyFolderUndo(made));
        }

        undo.Add(new DeleteFileUndo(Beside));
        if (File.Exists(path))
        {
            var copy = context.NewCopyPath(Path.GetFileName(path));
            File.Copy(path, copy);
            undo.Add(new RestoreFileUndo(path, copy));
        }
        else
        {
            undo.Add(new DeleteFileUndo(path));
        }

        return Task.FromResult(new StepChanges(undo, []));
    }

    // The outermost of the folders the file's needs and aren't there yet, which writing it makes.
    private static string? FolderMade(string folder)
    {
        string? made = null;
        for (var at = folder; at is not null && !Directory.Exists(at); at = Path.GetDirectoryName(at))
        {
            made = at;
        }

        return made;
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var beside = Beside;
        await File.WriteAllBytesAsync(beside, content, ct).ConfigureAwait(false);
        context.Faults.At($"write {Path.GetFileName(path)}");
        File.Move(beside, path, overwrite: true);
    }
}
