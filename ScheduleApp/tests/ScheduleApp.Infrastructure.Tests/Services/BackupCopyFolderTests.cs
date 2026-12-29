using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using ScheduleApp.Infrastructure.Services;

namespace ScheduleApp.Infrastructure.Tests.Services;

/// <summary>The second folder an administrator types for the server's backups (docs/adr/0020): what's refused, and why.</summary>
public sealed class BackupCopyFolderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("scheduleapp-copy-folder-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Test]
    [Arguments(@"Backups", "in full")]
    [Arguments(@"\Backups", "in full")]
    [Arguments(@"Q:\not there\at all", "doesn't find the folder")]
    public void A_folder_the_server_cant_reach_is_refused(string typed, string why)
    {
        var setting = () => Backups().EnsureCanCopyTo(typed);

        setting.Should().Throw<BusinessRuleException>().WithMessage($"*{why}*");
    }

    [Test]
    public void The_backups_own_folder_is_refused_however_it_s_typed()
    {
        var backups = Backups();

        var setting = () => backups.EnsureCanCopyTo(backups.Folder.ToUpperInvariant() + @"\");

        setting.Should().Throw<BusinessRuleException>().WithMessage("*the backups are in already*");
    }

    [Test]
    public void A_folder_that_takes_files_is_taken_and_left_empty()
    {
        var usb = Directory.CreateDirectory(Path.Combine(_root, "usb")).FullName;

        Backups().EnsureCanCopyTo(usb);

        Directory.EnumerateFileSystemEntries(usb).Should().BeEmpty();
    }

    [Test]
    public void A_folder_closed_to_the_server_is_refused_saying_whose_permission_it_needs()
    {
        var closed = Directory.CreateDirectory(Path.Combine(_root, "someone's OneDrive"));
        var me = WindowsIdentity.GetCurrent().User!;
        var refusal = new FileSystemAccessRule(me, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = closed.GetAccessControl();
        security.AddAccessRule(refusal);
        closed.SetAccessControl(security);

        var setting = () => Backups().EnsureCanCopyTo(closed.FullName);

        setting.Should().Throw<BusinessRuleException>().WithMessage(@"*may not write in*NT SERVICE\ScheduleAppServer*");
    }

    // No database is asked anything here.
    private DatabaseBackups Backups() => new(null!, Directory.CreateDirectory(Path.Combine(_root, "Backups")).FullName);
}
