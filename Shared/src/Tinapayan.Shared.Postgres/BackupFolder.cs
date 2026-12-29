using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// The backups folder, kept for the one Windows user who uses the app on the computer.
/// A backup holds the whole database, the app's password hash included, and restoring one runs whatever SQL it holds as
/// the app's role, so no other Windows user may read the folder or put a file in it. The app keeps it under ProgramData,
/// out of its own inheritance (which lets every user read, and make files), with Full Control for that user, SYSTEM and
/// the Administrators (the scripts that restore or remove the data run as one), inherited by every file in it. pg_dump
/// writes a backup as the user running the app. Whoever creates the folder owns it, and an owner may always change its
/// permissions, so this needs no administrator, and a folder made open to everyone, as the app made it before, is
/// closed by its owner's next backup. One another Windows user owns isn't used at all.
/// </summary>
[SupportedOSPlatform("windows")]
public static class BackupFolder
{
    private const InheritanceFlags ToFilesAndFolders = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    /// <summary>
    /// Creates <paramref name="folder"/> if it's missing, and makes it private to the Windows user running the app if it
    /// isn't: a BusinessRuleException when it belongs to another Windows user. An administrator running the app could change
    /// its permissions all the same, so whose it is gets asked first: taking it would end its owner's backups.
    /// </summary>
    public static void Ensure(string folder)
    {
        var user = WindowsIdentity.GetCurrent().User!;
        var directory = Directory.CreateDirectory(folder);
        try
        {
            var security = directory.GetAccessControl();
            if (!IsPrivateTo(security, user))
            {
                if (IsOwnedByAnother(security, user))
                {
                    throw new BusinessRuleException(AnotherUsersText(folder));
                }

                directory.SetAccessControl(PrivateTo(user));
            }

            // Every time, not only as the folder is closed: one closed by a version that left the files in it as they were,
            // or whose files weren't all closed then (one was open in another program), still has some others may read.
            foreach (var file in directory.EnumerateFiles().Where(file => IsOpenToOthers(file, user)).ToList())
            {
                Close(file);
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new BusinessRuleException(AnotherUsersText(folder), ex);
        }
    }

    /// <summary>
    /// Whether <paramref name="folder"/> is kept for another Windows user, so a backup by this one would take it from them
    /// (<see cref="Ensure"/>, run as an administrator): setup's --update-database, run as the user installing, leaves the
    /// update to the app instead (DatabaseUpdateCommand). One that isn't there, or is this user's own, isn't.
    /// </summary>
    public static bool IsAnotherUsers(string folder) =>
        Directory.Exists(folder) && IsAnotherUsers(new DirectoryInfo(folder).GetAccessControl(), WindowsIdentity.GetCurrent().User!);

    /// <summary>Kept for someone other than <paramref name="user"/>: not private to them, and not theirs to close.</summary>
    public static bool IsAnotherUsers(DirectorySecurity security, SecurityIdentifier user) =>
        !IsPrivateTo(security, user) && !user.Equals(security.GetOwner(typeof(SecurityIdentifier)));

    /// <summary>What's said of a folder this Windows user can't use, as another's is.</summary>
    public static string AnotherUsersText(string folder) =>
        $"The backups folder ({folder}) belongs to another Windows user, so this one can't keep backups in it. "
        + "Ask an administrator to make you its owner, or to delete it so the app makes it again for you.";

    /// <summary>
    /// Whether the folder <paramref name="security"/> is of is another Windows user's: neither <paramref name="user"/>'s, nor
    /// SYSTEM's or the Administrators', who own what an administrator's program makes.
    /// </summary>
    public static bool IsOwnedByAnother(DirectorySecurity security, SecurityIdentifier user) =>
        security.GetOwner(typeof(SecurityIdentifier)) is { } owner
        && !owner.Equals(user) && !owner.Equals(System) && !owner.Equals(Administrators);

    /// <summary>Whether someone besides <paramref name="user"/>, SYSTEM and the Administrators is allowed anything.</summary>
    private static bool IsOpenToOthers(FileInfo file, SecurityIdentifier user)
    {
        FileSecurity security;
        try
        {
            security = file.GetAccessControl();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Gone since it was listed, or not this user's to read, let alone to copy: not a reason to take no backup.
            return false;
        }

        return security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .OfType<FileSystemAccessRule>()
            .Any(rule => rule.AccessControlType == AccessControlType.Allow
                && !rule.IdentityReference.Equals(user) && !rule.IdentityReference.Equals(System) && !rule.IdentityReference.Equals(Administrators));
    }

    /// <summary>
    /// Puts a copy in <paramref name="file"/>'s place, which has the folder's permissions alone. Windows gives those to a file
    /// already in the folder only when this user may change its own, and not to one another Windows user wrote while the
    /// folder was everyone's: that one stayed open to whoever knew its name. The dates are kept, as a file the app didn't
    /// name is listed by them. One another program holds open is left as it is, not a reason to take no backup.
    /// </summary>
    private static void Close(FileInfo file)
    {
        var copy = file.FullName + ".closing";
        try
        {
            File.Copy(file.FullName, copy, overwrite: true);
            File.SetLastWriteTimeUtc(copy, file.LastWriteTimeUtc);
            File.Move(copy, file.FullName, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            File.Delete(copy);
        }
    }

    /// <summary>
    /// Whether <paramref name="security"/> already keeps the folder for <paramref name="user"/>: none of its parent's
    /// entries, none but the user's, SYSTEM's and the Administrators' own, the user's reaching every file, and owned by
    /// one of them (an owner may always change its permissions).
    /// </summary>
    private static bool IsPrivateTo(DirectorySecurity security, SecurityIdentifier user)
    {
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>().ToList();
        var owner = security.GetOwner(typeof(SecurityIdentifier));
        return security.AreAccessRulesProtected
            && (owner is null || owner.Equals(user) || owner.Equals(System) || owner.Equals(Administrators))
            && rules.All(rule => rule.AccessControlType == AccessControlType.Deny
                || rule.IdentityReference.Equals(user) || rule.IdentityReference.Equals(System) || rule.IdentityReference.Equals(Administrators))
            && rules.Any(rule => rule.AccessControlType == AccessControlType.Allow
                && rule.IdentityReference.Equals(user)
                && (rule.FileSystemRights & FileSystemRights.Modify) == FileSystemRights.Modify
                && (rule.InheritanceFlags & ToFilesAndFolders) == ToFilesAndFolders
                && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0);
    }

    /// <summary>
    /// The folder's permissions for <paramref name="user"/> alone: its parent's left out, and Full Control for the user,
    /// SYSTEM and the Administrators, inherited by everything in it, the files already there included as it's set. The
    /// user is made its owner, which a folder another user owns refuses without an administrator.
    /// </summary>
    private static DirectorySecurity PrivateTo(SecurityIdentifier user)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(user);
        foreach (var account in new[] { user, System, Administrators })
        {
            security.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, ToFilesAndFolders, PropagationFlags.None, AccessControlType.Allow));
        }

        return security;
    }
}
