using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// What setup installs where a PC lacks it (docs/adr/0003): each file found in the offline setup, beside setup (where
/// --layout put it), or downloaded, and run only once it's the file the list names; WebView2's whole installer taken
/// over its bootstrapper, which needs the internet; and a postgres password typed for PostgreSQL's old data never kept
/// before PostgreSQL has taken it.
/// </summary>
public class PrerequisitesTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-prerequisites-tests", Guid.NewGuid().ToString("N"));

    private string Work => Directory.CreateDirectory(Path.Combine(root, "work")).FullName;

    private string Beside => Directory.CreateDirectory(Path.Combine(root, "kit", "prerequisites")).FullName;

    private PayloadReader Payload()
    {
        var app = Directory.CreateDirectory(Path.Combine(root, "app")).FullName;
        File.WriteAllText(Path.Combine(app, "TinapayanCafe.Maui.exe"), "the app");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Setup.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Setup.Payloads.Payload.App, app)], "1.0.200", setup);
        return Setup.Payloads.Payload.Open(setup);
    }

    private static Prerequisite DotNet(byte[] content) =>
        new("DotNetRuntime", ".NET Runtime", "11.0.1", "dotnet-runtime-11.0.1-win-x64.exe", "https://builds.dotnet.microsoft.com/dotnet-runtime.exe",
            Sha256: Convert.ToHexStringLower(SHA256.HashData(content)));

    [Test]
    public async Task A_prerequisite_laid_out_beside_setup_is_taken_from_there_once_its_hash_is_the_lists()
    {
        using var payload = Payload();
        var content = Encoding.ASCII.GetBytes("the .NET runtime's installer");
        File.WriteAllBytes(Path.Combine(Beside, "dotnet-runtime-11.0.1-win-x64.exe"), content);

        var fetched = await Prerequisites.FetchAsync([DotNet(content)], SetupPackages.DotNetRuntime, payload, Work, Beside, null, Cancellation);

        fetched.Should().Be(Path.Combine(Work, "dotnet-runtime-11.0.1-win-x64.exe"));
        File.ReadAllBytes(fetched).Should().Equal(content);

        File.WriteAllText(Path.Combine(Beside, "dotnet-runtime-11.0.1-win-x64.exe"), "something else under its name");
        var changed = () => Prerequisites.FetchAsync([DotNet(content)], SetupPackages.DotNetRuntime, payload, Work, Beside, null, Cancellation);
        (await changed.Should().ThrowAsync<DamagedSetupException>()).WithMessage("*isn't the file setup's list names*");
        File.Exists(fetched).Should().BeFalse("a file that isn't the one listed is never left to run");
    }

    [Test]
    public async Task WebView2s_whole_installer_laid_out_is_taken_over_its_bootstrapper_which_needs_the_internet()
    {
        using var payload = Payload();
        Prerequisite[] list =
        [
            new("WebView2", "Microsoft Edge WebView2 Runtime (bootstrapper)", null, "MicrosoftEdgeWebview2Setup.exe", "https://go.microsoft.com/fwlink/p/?LinkId=2124703", Signer: "Microsoft Corporation"),
            new(Prerequisites.WebView2Offline, "Microsoft Edge WebView2 Runtime (x64, whole)", null, "MicrosoftEdgeWebView2RuntimeInstallerX64.exe", "https://go.microsoft.com/fwlink/?linkid=2124701", Signer: "Microsoft Corporation"),
        ];

        // A file Microsoft signed stands in for its installer: .NET's own library.
        File.Copy(typeof(object).Assembly.Location, Path.Combine(Beside, "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"));

        var fetched = await Prerequisites.FetchAsync(list, SetupPackages.WebView2, payload, Work, Beside, null, Cancellation);

        Path.GetFileName(fetched).Should().Be("MicrosoftEdgeWebView2RuntimeInstallerX64.exe");
    }

    [Test]
    public async Task A_password_typed_for_PostgreSQLs_old_data_goes_to_its_installer_and_is_kept_by_nobody_yet()
    {
        var programs = new FakePrograms();
        var windows = new FakeWindows().Ports with { Programs = programs };
        var typed = new PostgresPassword(PasswordSource.AskUnchecked, "typed-old-password", Path.Combine(Work, "kept.conf"));

        // Kept, it would be written to %ProgramData% and HKEY_LOCAL_MACHINE, which the tests, no administrator, can't write.
        var restart = await Prerequisites.InstallAsync(SetupPackages.PostgreSql, @"C:\work\postgresql-19.0-4-windows-x64.exe", typed, windows, Cancellation);

        restart.Should().BeFalse();
        programs.Arguments.Should().ContainInConsecutiveOrder("--superpassword", "typed-old-password");
        programs.Arguments.Should().ContainInConsecutiveOrder("--serverport", "5432");
    }

    private sealed class FakePrograms : IProgramRunner
    {
        public IReadOnlyList<string> Arguments { get; private set; } = [];

        public Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
            IProgress<string>? lines, CancellationToken ct)
        {
            Arguments = arguments;
            return Task.FromResult(new ProgramResult(0, "", ""));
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
