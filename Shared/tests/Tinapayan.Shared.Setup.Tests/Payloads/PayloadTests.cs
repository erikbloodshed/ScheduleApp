using AwesomeAssertions;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Tests.Payloads;

/// <summary>
/// What setup carries (docs/adr/0003): the app, the Price API and the scripts appended to its exe, and put where an install
/// puts them, each file checked; a setup file cut short, changed, or not a setup at all refused in words before anything
/// is unpacked.
/// </summary>
public class PayloadTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-payload-tests", Guid.NewGuid().ToString("N"));

    private string Stub => Path.Combine(root, "stub.exe");

    private string Setup => Path.Combine(root, "TinapayanCafe-Setup-1.0.200.exe");

    public PayloadTests()
    {
        Write(@"app\TinapayanCafe.Maui.exe", "the app");
        Write(@"app\runtimes\win-x64\native\WebView2Loader.dll", "a native library");
        Write(@"priceapi\TinapayanCafe.PriceApi.exe", "the price api");
        Write(@"scripts\Undo-Update.ps1", "# a script");
        File.WriteAllBytes(Stub, [0x4D, 0x5A, 1, 2, 3, 4, 5]);
    }

    private void Write(string relative, string text)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private PayloadManifest Pack() => Payload.Write(Stub,
        [(Payload.App, Path.Combine(root, "app")), (Payload.Service, Path.Combine(root, "priceapi")), (Payload.Scripts, Path.Combine(root, "scripts"))],
        "1.0.200", Setup);

    [Test]
    public async Task What_setup_carries_comes_out_where_an_install_puts_it()
    {
        var manifest = Pack();
        manifest.Files.Should().HaveCount(4);

        using var payload = Payload.Open(Setup);
        payload.Manifest.Version.Should().Be("1.0.200");
        payload.Source("PriceApi", Payload.App, Payload.Service, Payload.Scripts).Files.Select(file => file.RelativePath).Should().BeEquivalentTo(
            "TinapayanCafe.Maui.exe", @"runtimes\win-x64\native\WebView2Loader.dll", @"PriceApi\TinapayanCafe.PriceApi.exe", @"Scripts\Undo-Update.ps1");

        var staged = Path.Combine(root, "staged");
        var runner = new TransactionRunner(new TransactionContext(Path.Combine(root, "rollback")) { RetryDelays = [] }, Path.Combine(root, "journal.jsonl"));
        var outcome = await runner.RunAsync([new StageFilesStep(payload.Source("PriceApi", Payload.App, Payload.Service), staged, "Unpacking")], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        File.ReadAllText(Path.Combine(staged, @"PriceApi\TinapayanCafe.PriceApi.exe")).Should().Be("the price api");
        File.ReadAllText(Path.Combine(staged, @"runtimes\win-x64\native\WebView2Loader.dll")).Should().Be("a native library");
        Directory.Exists(Path.Combine(staged, "Scripts")).Should().BeFalse("only the parts asked for");
        File.ReadAllBytes(Setup).Take(7).Should().Equal(File.ReadAllBytes(Stub), "the exe runs as it was built");
    }

    [Test]
    public void A_setup_without_the_app_or_the_service_it_runs_isnt_made()
    {
        var app = (Payload.App, Path.Combine(root, "app"));
        var service = (Payload.Service, Path.Combine(root, "priceapi"));

        Payload.Missing(TestApps.WithApi, [app, service]).Should().BeNull();
        Payload.Missing(TestApps.Plain, [app]).Should().BeNull("it runs no service");
        Payload.Missing(TestApps.WithApi, [app]).Should().Contain("TinapayanCafe.PriceApi.exe").And.Contain("Build-Installer.ps1");
        Payload.Missing(TestApps.WithApi, [app, (Payload.Service, Path.Combine(root, "scripts"))]).Should().Contain("TinapayanCafe.PriceApi.exe", "the folder hasn't it");
        Payload.Missing(TestApps.Plain, [service]).Should().Contain("TinapayanCafe.Maui.exe");
    }

    [Test]
    public void A_setup_file_changed_anywhere_in_what_it_carries_is_refused()
    {
        Pack();
        var bytes = File.ReadAllBytes(Setup);
        bytes[20] ^= 0xFF;
        File.WriteAllBytes(Setup, bytes);

        var open = () => Payload.Open(Setup);

        open.Should().Throw<DamagedSetupException>().WithMessage("*is damaged*Download it, or copy it, again*");
    }

    [Test]
    public void A_setup_file_cut_short_is_refused()
    {
        Pack();
        var bytes = File.ReadAllBytes(Setup);
        File.WriteAllBytes(Setup, bytes[..(bytes.Length / 2)]);

        var open = () => Payload.Open(Setup);

        open.Should().Throw<DamagedSetupException>();
    }

    [Test]
    public void An_exe_carrying_nothing_says_it_isnt_a_setup()
    {
        var open = () => Payload.Open(Stub);

        open.Should().Throw<DamagedSetupException>().WithMessage("*carries nothing to install*");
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
