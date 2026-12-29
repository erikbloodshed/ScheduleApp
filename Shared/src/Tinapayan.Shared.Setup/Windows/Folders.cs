using System.Security.AccessControl;
using System.Security.Principal;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Who may reach setup's and the app's API's folders (the repository's docs/adr/0003): setup's own (its journal, rollback copies, logs
/// and copy of itself), the kept postgres password's, and the app's API's (its settings and key, and its role's
/// password file) are for Administrators and SYSTEM, the app's API's for its service too. A folder's protection is its
/// own (inheritance off), so nothing above it lets anyone else in.
/// </summary>
public static class Folders
{
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    /// <summary>
    /// The folder made if it isn't there and kept for Administrators and SYSTEM; <paramref name="usersMayRun"/> lets
    /// everyone read and run what's in it (setup's copy of itself, run from Apps &amp; features), and
    /// <paramref name="usersMayOpen"/> only see what's in the folder itself (the app's API's, to find its log);
    /// <paramref name="service"/> lets a service's account change what's in it, or only read it with
    /// <paramref name="serviceReadsOnly"/> (the app's API's settings and key). <paramref name="also"/> keeps someone else
    /// in with full control: the tests' own user, as they run without an administrator's rights; setup, run as one, gives
    /// none.
    /// </summary>
    public static void Protect(string path, bool usersMayRun = false, string? service = null, SecurityIdentifier? also = null,
        bool serviceReadsOnly = false, bool usersMayOpen = false)
    {
        var folder = Directory.CreateDirectory(path);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(Rule(Administrators, FileSystemRights.FullControl));
        security.AddAccessRule(Rule(System, FileSystemRights.FullControl));
        if (usersMayRun)
        {
            security.AddAccessRule(Rule(Users, FileSystemRights.ReadAndExecute));
        }
        else if (usersMayOpen)
        {
            security.AddAccessRule(new FileSystemAccessRule(Users, FileSystemRights.ReadAndExecute, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
        }

        if (service is not null)
        {
            security.AddAccessRule(Rule(new NTAccount("NT SERVICE", service), serviceReadsOnly ? FileSystemRights.ReadAndExecute : FileSystemRights.Modify));
        }

        if (also is not null)
        {
            security.AddAccessRule(Rule(also, FileSystemRights.FullControl));
        }

        // Its owner could let themselves in again: whoever made the folder, it's the administrators' from here on.
        if (IsAdministrator)
        {
            security.SetOwner(Administrators);
        }

        folder.SetAccessControl(security);
    }

    /// <summary>
    /// A folder only setup makes, before it's used: one already there that isn't the administrators' was made by someone
    /// else (anyone may make a folder in ProgramData), so it's taken away, with whatever they put in it for setup to read.
    /// </summary>
    public static void TakeOver(string path)
    {
        var folder = new DirectoryInfo(path);
        if (!IsAdministrator || !folder.Exists)
        {
            return;
        }

        var owner = folder.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier));
        if (!Administrators.Equals(owner) && !System.Equals(owner))
        {
            // A link's own entry goes, never what it leads to.
            folder.Delete(recursive: !folder.Attributes.HasFlag(FileAttributes.ReparsePoint));
        }
    }

    // Setup always runs as one; its tests don't.
    private static bool IsAdministrator
    {
        get
        {
            using var user = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(user).IsInRole(Administrators);
        }
    }

    /// <summary>The folder's protection as SDDL, or null when there's no folder.</summary>
    public static string? Sddl(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access) : null;

    public static void SetSddl(string path, string sddl)
    {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
        new DirectoryInfo(path).SetAccessControl(security);
    }

    private static FileSystemAccessRule Rule(IdentityReference who, FileSystemRights rights) =>
        new(who, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow);
}

/// <summary>
/// A folder put back as it was, from the copy taken before the step changed it (its files and its protection), or taken
/// away where there was none: the app's API's settings folder, the kept postgres password's.
/// </summary>
/// <param name="Copy">The copy in the rollback folder; null when there was no folder.</param>
public sealed record RestoreFolderUndo(string Path, string? Copy, string? Sddl) : UndoAction
{
    public override string Describe() => Copy is null ? $"Took away {Path}" : $"Put {Path} back as it was";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (Copy is not null && !Directory.Exists(Copy))
        {
            // Put back already, the copy dropped with the rollback folder: nothing more to do.
            return Task.CompletedTask;
        }

        FileOperations.DeleteFolder(Path);
        if (Copy is null)
        {
            return Task.CompletedTask;
        }

        Directory.CreateDirectory(Path);
        if (Sddl is not null)
        {
            Folders.SetSddl(Path, Sddl);
        }

        foreach (var file in Directory.EnumerateFiles(Copy, "*", SearchOption.AllDirectories))
        {
            var target = System.IO.Path.Combine(Path, System.IO.Path.GetRelativePath(Copy, file));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A folder's protection put back as it was (one whose files setup never touches).</summary>
/// <param name="Sddl">Its protection before; null when there was no folder, which is taken away again if it's empty.</param>
public sealed record RestoreFolderProtectionUndo(string Path, string? Sddl) : UndoAction
{
    public override string Describe() => $"Put back who may reach {Path}";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (Sddl is not null)
        {
            if (Directory.Exists(Path))
            {
                Folders.SetSddl(Path, Sddl);
            }
        }
        else if (Directory.Exists(Path) && !Directory.EnumerateFileSystemEntries(Path).Any())
        {
            Directory.Delete(Path);
        }

        return Task.CompletedTask;
    }
}

/// <summary>How to put a folder back: a copy of it, with its protection, taken into the rollback folder now.</summary>
public static class FolderSnapshot
{
    public static UndoAction Take(TransactionContext context, string path)
    {
        if (!Directory.Exists(path))
        {
            return new RestoreFolderUndo(path, null, null);
        }

        var copy = context.NewCopyPath(Path.GetFileName(path));
        Directory.CreateDirectory(copy);
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(copy, Path.GetRelativePath(path, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return new RestoreFolderUndo(path, copy, Folders.Sddl(path));
    }
}
