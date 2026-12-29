using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using ScheduleApp.Setup.Servers;

namespace ScheduleApp.Setup.Tests.Servers;

/// <summary>
/// Who may reach ScheduleApp Server's backups (docs/adr/0026), tried on a folder of the temp folder and a service every Windows PC
/// has: the service, SYSTEM and Administrators alone, whoever could before; and as it was, once a failed install is put back.
/// </summary>
public class KeepBackupsStepTests : IDisposable
{
    private const string AnyService = "EventLog";

    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "scheduleapp-backups-tests", Guid.NewGuid().ToString("N"));

    [Test]
    public async Task Backups_every_user_could_read_are_kept_for_ScheduleApp_Server_and_administrators_and_an_undo_leaves_them_as_they_were()
    {
        var folder = OpenToUsers(Path.Combine(root, "Backups"));
        var backup = new FileInfo(Path.Combine(folder.FullName, "scheduleapp_before-update.backup"));
        await File.WriteAllTextAsync(backup.FullName, "the whole database", Cancellation);
        WhoMay(backup.GetAccessControl()).Should().Contain(Users);
        var before = Folders.Sddl(folder.FullName);
        var context = new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [] };
        var step = new KeepBackupsStep(folder.FullName, AnyService, "Its backups");

        var changes = await step.CaptureAsync(context, Cancellation);
        await step.RunAsync(context, null, Cancellation);

        SecurityIdentifier[] kept =
        [
            new(WellKnownSidType.BuiltinAdministratorsSid, null),
            new(WellKnownSidType.LocalSystemSid, null),
            (SecurityIdentifier)new NTAccount("NT SERVICE", AnyService).Translate(typeof(SecurityIdentifier)),
        ];
        WhoMay(folder.GetAccessControl()).Should().BeEquivalentTo(kept);
        WhoMay(backup.GetAccessControl()).Should().BeEquivalentTo(kept, "the ones already there included");

        foreach (var undo in changes.Undo)
        {
            await undo.UndoAsync(context, Cancellation);
        }

        Folders.Sddl(folder.FullName).Should().Be(before);
        (await File.ReadAllTextAsync(backup.FullName, Cancellation)).Should().Be("the whole database");
    }

    // A folder as ProgramData's are: whoever uses the PC may read what's in it.
    private static DirectoryInfo OpenToUsers(string path)
    {
        var folder = Directory.CreateDirectory(path);
        var security = folder.GetAccessControl(AccessControlSections.Access);
        security.AddAccessRule(new FileSystemAccessRule(
            Users, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(security);
        return folder;
    }

    private static IEnumerable<SecurityIdentifier> WhoMay(FileSystemSecurity security) =>
        security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Select(rule => (SecurityIdentifier)rule.IdentityReference);

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }
}
