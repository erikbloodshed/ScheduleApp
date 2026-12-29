using System.Text.Json.Serialization;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>
/// How to put back one thing a step changes, recorded in the journal before the step changes it (the repository's docs/adr/0003). Run on
/// a failure, a cancel or by the next setup after a crash, by a process that may know nothing but the journal: so it's
/// data, written as JSON with its kind, and it does its own putting back. It's safe to run twice, and after a step that
/// only half ran or never started.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DeleteFolderUndo), "delete-folder")]
[JsonDerivedType(typeof(SwapBackUndo), "swap-back")]
[JsonDerivedType(typeof(RestoreFileUndo), "restore-file")]
[JsonDerivedType(typeof(DeleteFileUndo), "delete-file")]
[JsonDerivedType(typeof(DeleteEmptyFolderUndo), "delete-empty-folder")]
[JsonDerivedType(typeof(RestoreRegistryKeyUndo), "restore-registry-key")]
[JsonDerivedType(typeof(RestoreFolderUndo), "restore-folder")]
[JsonDerivedType(typeof(RestoreFolderProtectionUndo), "restore-folder-protection")]
[JsonDerivedType(typeof(RestoreDatabaseCopyUndo), "restore-database-copy")]
[JsonDerivedType(typeof(RestoreServiceUndo), "restore-service")]
[JsonDerivedType(typeof(ServiceRunningUndo), "service-running")]
[JsonDerivedType(typeof(RemoveFirewallRuleUndo), "remove-firewall-rule")]
[JsonDerivedType(typeof(AddFirewallRuleUndo), "add-firewall-rule")]
[JsonDerivedType(typeof(ReinstallMsiUndo), "reinstall-msi")]
[JsonDerivedType(typeof(RestoreRoleUndo), "restore-role")]
[JsonDerivedType(typeof(DropDatabaseUndo), "drop-database")]
[JsonDerivedType(typeof(DropSectionUndo), "drop-section")]
[JsonDerivedType(typeof(RestoreSectionUndo), "restore-section")]
[JsonDerivedType(typeof(ReaderAccessUndo), "reader-access")]
[JsonDerivedType(typeof(ReopenDatabaseUndo), "reopen-database")]
[JsonDerivedType(typeof(ReloadPostgresUndo), "reload-postgres")]
[JsonDerivedType(typeof(PutBackCachedSetupUndo), "put-back-cached-setup")]
public abstract record UndoAction
{
    /// <summary>What it puts back, in words, for the screen and the log.</summary>
    public abstract string Describe();

    public abstract Task UndoAsync(TransactionContext context, CancellationToken ct);
}

/// <summary>
/// What's dropped once the install is done, and only then: the version set aside, a copy of the database. Recorded with
/// the step, so a setup that finds the install done but its cleanup not finishes it. A failure here is a warning.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(DeleteFolderCommit), "delete-folder")]
[JsonDerivedType(typeof(DropDatabaseCommit), "drop-database")]
[JsonDerivedType(typeof(DeleteOtherCachedSetupsCommit), "delete-other-cached-setups")]
[JsonDerivedType(typeof(RemoveCachedSetupCommit), "remove-cached-setup")]
public abstract record CommitAction
{
    public abstract string Describe();

    public abstract Task CommitAsync(TransactionContext context, CancellationToken ct);
}

/// <summary>A folder the step makes, taken away again (a new version staged beside the installed one).</summary>
public sealed record DeleteFolderUndo(string Path) : UndoAction
{
    public override string Describe() => $"Took away {Path}";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        FileOperations.DeleteFolder(Path);
        return Task.CompletedTask;
    }
}

/// <summary>
/// A folder swapped for a new one (or set aside, for an uninstall), put back: the one in its place taken away, the one set
/// aside renamed back. Whatever point the swap stopped at, what's there is put right.
/// </summary>
/// <param name="TargetExisted">There was a folder in its place before: none on a first install.</param>
public sealed record SwapBackUndo(string Target, string Aside, bool TargetExisted) : UndoAction
{
    public override string Describe() => TargetExisted ? $"Put {Target} back as it was" : $"Took away {Target}";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (Directory.Exists(Aside))
        {
            FileOperations.DeleteFolder(Target);
            FileOperations.MoveFolder(Aside, Target, context.RetryDelays);
        }
        else if (!TargetExisted)
        {
            FileOperations.DeleteFolder(Target);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A file the step overwrites, put back from the copy taken before it did (in the rollback folder).</summary>
public sealed record RestoreFileUndo(string Path, string Copy) : UndoAction
{
    public override string Describe() => $"Put {Path} back as it was";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (File.Exists(Copy))
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.Copy(Copy, Path, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A file the step makes where there was none, taken away again.</summary>
public sealed record DeleteFileUndo(string Path) : UndoAction
{
    public override string Describe() => $"Took away {Path}";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (File.Exists(Path))
        {
            File.SetAttributes(Path, FileAttributes.Normal);
            File.Delete(Path);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// A folder the step made to put a file in, taken away again, but only while nothing's in it but empty folders: anything
/// another program put there since stays.
/// </summary>
public sealed record DeleteEmptyFolderUndo(string Path) : UndoAction
{
    public override string Describe() => $"Took away {Path}";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (Directory.Exists(Path) && !Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories).Any())
        {
            Directory.Delete(Path, recursive: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A folder dropped once the install is done: the version set aside.</summary>
public sealed record DeleteFolderCommit(string Path) : CommitAction
{
    public override string Describe() => $"Took away {Path}";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        FileOperations.DeleteFolder(Path);
        return Task.CompletedTask;
    }
}
