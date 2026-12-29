using System.Security.AccessControl;
using System.Security.Principal;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// Who may reach setup's and the Price API's folders (docs/adr/0003): kept for Administrators and SYSTEM, nothing above them
/// letting anyone else in; and a folder put back as it was, its files and its protection, after a failed install.
/// </summary>
public class FolderTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    // The tests run without an administrator's rights: a folder they protect keeps them in, as setup, an administrator, is.
    private static readonly SecurityIdentifier Me = WindowsIdentity.GetCurrent().User!;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-folder-tests", Guid.NewGuid().ToString("N"));

    private static IEnumerable<SecurityIdentifier> WhoMay(string path) =>
        new DirectoryInfo(path).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().Select(rule => (SecurityIdentifier)rule.IdentityReference);

    [Test]
    public void A_protected_folder_lets_in_Administrators_and_SYSTEM_alone_and_inherits_nothing()
    {
        var folder = Path.Combine(root, "Backups");

        Folders.Protect(folder);

        var security = new DirectoryInfo(folder).GetAccessControl();
        security.AreAccessRulesProtected.Should().BeTrue();
        WhoMay(folder).Should().BeEquivalentTo([new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)]);
        Folders.Protect(Path.Combine(root, "Cache"), usersMayRun: true);
        WhoMay(Path.Combine(root, "Cache")).Should().Contain(Users);
    }

    [Test]
    public async Task A_folder_changed_by_a_failed_install_comes_back_with_its_files_and_its_protection()
    {
        var folder = Path.Combine(root, "PriceApi");
        Folders.Protect(folder, usersMayRun: true, also: Me);
        File.WriteAllText(Path.Combine(folder, "priceapi.json"), "{\"old\":true}");
        Directory.CreateDirectory(Path.Combine(folder, "logs"));
        File.WriteAllText(Path.Combine(folder, "logs", "priceapi.log"), "old log");
        var sddl = Folders.Sddl(folder);
        var runner = new TransactionRunner(new TransactionContext(Path.Combine(root, "rollback"), new FaultPlan().FailAt("step 0 ran")) { RetryDelays = [] }, Path.Combine(root, "journal.jsonl"));

        await runner.RunAsync([new ChangeFolderStep(folder)], "tests", null, Cancellation);

        File.ReadAllText(Path.Combine(folder, "priceapi.json")).Should().Be("{\"old\":true}");
        File.ReadAllText(Path.Combine(folder, "logs", "priceapi.log")).Should().Be("old log");
        File.Exists(Path.Combine(folder, "pgpass.conf")).Should().BeFalse();
        Folders.Sddl(folder).Should().Be(sddl);
    }

    [Test]
    public async Task A_folder_a_failed_install_made_is_taken_away()
    {
        var folder = Path.Combine(root, "Postgres");
        var runner = new TransactionRunner(new TransactionContext(Path.Combine(root, "rollback"), new FaultPlan().FailAt("step 0 ran")) { RetryDelays = [] }, Path.Combine(root, "journal.jsonl"));

        var outcome = await runner.RunAsync([new ChangeFolderStep(folder)], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        Directory.Exists(folder).Should().BeFalse();
    }

    /// <summary>A step that changes a folder: protects it, overwrites a file, adds another, takes one away.</summary>
    private sealed class ChangeFolderStep(string folder) : ITransactionStep
    {
        public string Title => "Changing a folder";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(FolderSnapshot.Take(context, folder)));

        public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            Folders.Protect(folder, also: Me);
            File.WriteAllText(Path.Combine(folder, "priceapi.json"), "{\"new\":true}");
            File.WriteAllText(Path.Combine(folder, "pgpass.conf"), "localhost:*:*:tinapayancafe:secret");
            if (Directory.Exists(Path.Combine(folder, "logs")))
            {
                Directory.Delete(Path.Combine(folder, "logs"), recursive: true);
            }

            return Task.CompletedTask;
        }
    }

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
