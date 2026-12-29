using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>Whose a backups folder is. That the app closes it to its one Windows user is in each app's DatabaseBackupsTests.</summary>
public sealed class BackupFolderTests
{
    [SupportedOSPlatform("windows")]
    private static SecurityIdentifier Me => WindowsIdentity.GetCurrent().User!;

    // An administrator's copy of the app may change any folder's permissions, so whose it is has to be asked.
    [Test]
    [SupportedOSPlatform("windows")]
    public void A_folder_is_another_windows_users_by_its_owner_unless_that_is_the_system_or_the_administrators()
    {
        BackupFolder.IsOwnedByAnother(OwnedBy(new SecurityIdentifier("S-1-5-21-1-2-3-1001")), Me).Should().BeTrue();
        BackupFolder.IsOwnedByAnother(OwnedBy(Me), Me).Should().BeFalse();
        BackupFolder.IsOwnedByAnother(OwnedBy(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)), Me).Should().BeFalse();
        BackupFolder.IsOwnedByAnother(OwnedBy(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)), Me).Should().BeFalse();

        static DirectorySecurity OwnedBy(SecurityIdentifier owner)
        {
            var security = new DirectorySecurity();
            security.SetOwner(owner);
            return security;
        }
    }

    // The folder kept for one Windows user (BackupFolder): an update run as another, setup's, mustn't take it from them.
    [Test]
    [SupportedOSPlatform("windows")]
    public void A_backups_folder_kept_for_another_user_is_theirs_and_one_open_or_this_users_own_isnt()
    {
        var me = Me;
        var someoneElse = new SecurityIdentifier("S-1-5-21-1000000001-1000000002-1000000003-1001");

        BackupFolder.IsAnotherUsers(PrivateTo(someoneElse, owner: someoneElse), me).Should().BeTrue();
        BackupFolder.IsAnotherUsers(PrivateTo(me, owner: me), me).Should().BeFalse();
        var open = new DirectorySecurity();
        open.SetOwner(me);
        open.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        BackupFolder.IsAnotherUsers(open, me).Should().BeFalse("its owner closes it to themselves, as the app does");
        open.SetOwner(someoneElse);
        BackupFolder.IsAnotherUsers(open, me).Should().BeTrue();
    }

    // A folder closed by a version that left its files as they were: one another Windows user wrote kept its own entries.
    [Test]
    [SupportedOSPlatform("windows")]
    public void A_file_still_open_to_others_in_a_folder_closed_already_is_closed()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"tinapayan-folder-{Guid.NewGuid():N}");
        try
        {
            BackupFolder.Ensure(folder);
            var file = new FileInfo(Path.Combine(folder, "old.backup"));
            File.WriteAllText(file.FullName, "the data");
            var written = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
            var security = file.GetAccessControl();
            security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.Read, AccessControlType.Allow));
            file.SetAccessControl(security);
            file.LastWriteTimeUtc = written;

            BackupFolder.Ensure(folder);

            file.Refresh();
            file.GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
                .OfType<FileSystemAccessRule>().Should().NotContain(rule => rule.IdentityReference.Equals(users));
            File.ReadAllText(file.FullName).Should().Be("the data");
            file.LastWriteTimeUtc.Should().Be(written, "a file the app didn't name is listed by its date");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [SupportedOSPlatform("windows")]
    private static DirectorySecurity PrivateTo(SecurityIdentifier user, SecurityIdentifier owner)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(owner);
        security.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }
}
