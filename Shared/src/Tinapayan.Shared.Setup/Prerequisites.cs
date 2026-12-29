using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup;

/// <summary>A prerequisite as Shared/installer/prerequisites.json lists it: where it's downloaded from, and how it's checked.</summary>
public sealed record Prerequisite(string Id, string Name, string? Version, string File, string Url, string? Sha512 = null, string? Sha256 = null, string? Signer = null);

public sealed record PrerequisiteList(IReadOnlyList<Prerequisite> Prerequisites);

/// <summary>The postgres password PostgreSQL is installed with: where it comes from, the one made or typed, and the file it's kept in.</summary>
public sealed record PostgresPassword(PasswordSource Source, string? Password, string KeptFile);

/// <summary>How a download is going.</summary>
public sealed record DownloadProgress(long Done, long? Total);

/// <summary>
/// The prerequisites a PC lacks, installed before the transaction and kept whatever happens after (the repository's docs/adr/0003):
/// taken from the offline setup, or downloaded into setup's own folder, and checked right before each runs, by its
/// SHA-512 or SHA-256, or, for WebView2's, whose addresses serve the latest, by its Authenticode signature and its signer.
/// </summary>
public static partial class Prerequisites
{
    public const string ListName = "prerequisites.json";

    /// <summary>The list setup carries (in its prerequisites part).</summary>
    public static async Task<IReadOnlyList<Prerequisite>> ReadAsync(PayloadReader payload, string workFolder, CancellationToken ct)
    {
        var listed = payload.Manifest.Files.FirstOrDefault(file => file.Part == Payload.Prerequisites && file.Path == ListName)
                     ?? throw new DamagedSetupException("Setup carries no list of its prerequisites: it isn't one Build-Installer made.");
        var path = Path.Combine(workFolder, ListName);
        await payload.ExtractAsync(listed, path, ct).ConfigureAwait(false);
        await using var file = File.OpenRead(path);
        return (await JsonSerializer.DeserializeAsync(file, PrerequisitesJson.Default.PrerequisiteList, ct).ConfigureAwait(false))?.Prerequisites
               ?? throw new DamagedSetupException("Setup's list of its prerequisites is damaged.");
    }

    /// <summary>The whole WebView2 installer's id in the list, which needs no internet, as its bootstrapper does.</summary>
    public const string WebView2Offline = "WebView2Offline";

    /// <summary>
    /// The prerequisite's installer, in <paramref name="workFolder"/>: out of the offline setup if it carries it, else from
    /// <paramref name="besideFolder"/> (the prerequisites folder --layout puts beside setup), else downloaded; for WebView2,
    /// its whole installer first wherever it's found. Then checked: a file that isn't what's listed is never run.
    /// </summary>
    public static async Task<string> FetchAsync(IReadOnlyList<Prerequisite> list, string id, PayloadReader payload, string workFolder,
        string? besideFolder, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var wanted = list.Single(item => item.Id == SetupPackages.ListedAs(id));
        IReadOnlyList<Prerequisite> found = id == SetupPackages.WebView2 && list.FirstOrDefault(item => item.Id == WebView2Offline) is { } whole ? [whole, wanted] : [wanted];
        foreach (var candidate in found)
        {
            var path = Path.Combine(workFolder, candidate.File);
            if (Carried(payload, candidate.File) is { } inSetup)
            {
                await payload.ExtractAsync(inSetup, path, ct).ConfigureAwait(false);
                return await CheckedAsync(candidate, path, ct).ConfigureAwait(false);
            }

            if (besideFolder is not null && Path.Combine(besideFolder, candidate.File) is var beside && File.Exists(beside))
            {
                File.Copy(beside, path, overwrite: true);
                return await CheckedAsync(candidate, path, ct).ConfigureAwait(false);
            }
        }

        var downloaded = Path.Combine(workFolder, wanted.File);
        await DownloadAsync(wanted, downloaded, progress, ct).ConfigureAwait(false);
        return await CheckedAsync(wanted, downloaded, ct).ConfigureAwait(false);
    }

    private static async Task<string> CheckedAsync(Prerequisite prerequisite, string path, CancellationToken ct)
    {
        if (!await IsAsListedAsync(prerequisite, path, ct).ConfigureAwait(false))
        {
            File.Delete(path);
            throw new DamagedSetupException($"{prerequisite.File}, from {prerequisite.Url}, isn't the file setup's list names (its hash or signature): it wasn't run.");
        }

        return path;
    }

    /// <summary>
    /// Runs the prerequisite's installer with nothing to ask: true when it wants Windows restarted. PostgreSQL's gets the
    /// postgres password, kept on the PC first when setup made it (the repository's docs/adr/0003), and its port, 5432.
    /// </summary>
    public static async Task<bool> InstallAsync(string id, string installer, PostgresPassword postgres, WindowsPorts ports, CancellationToken ct)
    {
        IReadOnlyList<string> arguments = id switch
        {
            SetupPackages.WebView2 => ["/silent", "/install"],
            SetupPackages.PostgreSql => PostgresInstallRules.InstallerArgumentList(PostgresPortRules.Default, PostgresPasswordFor(postgres)),
            SetupPackages.PostgreSqlTools => PostgresInstallRules.ToolsArgumentList,
            _ => ["/install", "/quiet", "/norestart"],
        };
        var result = await ports.Programs.RunAsync(installer, arguments, null, null, ct).ConfigureAwait(false);
        return result.ExitCode switch
        {
            0 or 1638 => false,
            3010 or 1641 => true,
            _ => throw new InvalidOperationException(id == SetupPackages.PostgreSql
                ? $"PostgreSQL 19 couldn't be installed (its installer ended with {result.ExitCode}). Its log is in %TEMP% (install-postgresql.log)."
                : $"The {SetupPackages.NameOf(id)} couldn't be installed (its installer ended with {result.ExitCode})."),
        };
    }

    // The postgres password PostgreSQL is installed with: the one setup made, kept before it's used, so a failed install
    // never leaves a password nobody knows; the one typed for the data an uninstall left, kept only once setup has
    // checked PostgreSQL takes it (KeepPostgresPasswordStep, in the transaction), as that data keeps its own password
    // whatever it's given, and a mistyped one kept would never be asked for again; or the one kept where it's installed
    // again over the data an earlier setup made.
    private static string PostgresPasswordFor(PostgresPassword postgres)
    {
        if (postgres.Source == PasswordSource.Generate && postgres.Password is { } made)
        {
            KeptPassword.Write(made);
            return made;
        }

        if (postgres.Source == PasswordSource.AskUnchecked && postgres.Password is { } typed)
        {
            return typed;
        }

        return PgPassRules.PasswordOf(File.ReadAllLines(postgres.KeptFile), "localhost", PostgresPortRules.Default, "postgres", "postgres")
               ?? throw new InvalidOperationException($"The postgres password isn't in {postgres.KeptFile}, where setup keeps it.");
    }

    private static PayloadFile? Carried(PayloadReader payload, string file) =>
        payload.Manifest.Files.FirstOrDefault(carried => carried.Part == Payload.Prerequisites && carried.Path == file);

    private static async Task DownloadAsync(Prerequisite prerequisite, string path, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            using var response = await client.GetAsync(new Uri(prerequisite.Url), HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var from = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var to = File.Create(path);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                progress?.Report(new DownloadProgress(done, total));
            }
        }
        catch (HttpRequestException failed)
        {
            throw new InvalidOperationException($"{prerequisite.Name} couldn't be downloaded from {prerequisite.Url}: {failed.Message} Check this PC's internet, or use the offline setup.", failed);
        }
    }

    private static async Task<bool> IsAsListedAsync(Prerequisite prerequisite, string path, CancellationToken ct)
    {
        await using var file = File.OpenRead(path);
        if (prerequisite.Sha512 is { } sha512)
        {
            return Convert.ToHexString(await SHA512.HashDataAsync(file, ct).ConfigureAwait(false)).Equals(sha512, StringComparison.OrdinalIgnoreCase);
        }

        if (prerequisite.Sha256 is { } sha256)
        {
            return Convert.ToHexString(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
        }

        return prerequisite.Signer is { Length: > 0 } signer && IsSignedBy(path, signer);
    }

    /// <summary>
    /// Authenticode, as Windows checks it (signed, unchanged since, by a certificate that chains to one Windows trusts),
    /// and the signing certificate's organisation the one named (O=Microsoft Corporation), as Build-Installer checks it: a
    /// file Windows trusts but someone else signed isn't the one listed.
    /// </summary>
    internal static unsafe bool IsSignedBy(string path, string organisation)
    {
        var genericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* file = path)
        {
            var fileInfo = new WinTrustFileInfo { Size = (uint)sizeof(WinTrustFileInfo), FilePath = (IntPtr)file };
            var data = new WinTrustData
            {
                Size = (uint)sizeof(WinTrustData),
                UiChoice = 2,
                RevocationChecks = 0,
                UnionChoice = 1,
                File = (IntPtr)(&fileInfo),
                StateAction = StateActionVerify,
            };
            var trusted = WinVerifyTrust(new IntPtr(-1), genericVerifyV2, ref data) == 0;
            try
            {
                return trusted && SignerOrganisation(data.StateData) == organisation;
            }
            finally
            {
                // What the check kept, to read the signer from, let go.
                data.StateAction = StateActionClose;
                _ = WinVerifyTrust(new IntPtr(-1), genericVerifyV2, ref data);
            }
        }
    }

    // The first signer's own certificate (the chain's first), from what WinVerifyTrust kept, and its subject's O=.
    private static unsafe string? SignerOrganisation(IntPtr state)
    {
        var provider = state == IntPtr.Zero ? IntPtr.Zero : WTHelperProvDataFromStateData(state);
        var signer = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, 0, 0);
        if (signer == IntPtr.Zero || ((ProviderSigner*)signer)->CertCount == 0 || ((ProviderSigner*)signer)->CertChain == IntPtr.Zero)
        {
            return null;
        }

        using var certificate = new X509Certificate2(((ProviderCert*)((ProviderSigner*)signer)->CertChain)->Cert);
        return certificate.SubjectName.EnumerateRelativeDistinguishedNames()
            .FirstOrDefault(name => name.GetSingleElementType().Value == "2.5.4.10")?.GetSingleElementValue();
    }

    private const uint StateActionVerify = 1;
    private const uint StateActionClose = 2;

    // CRYPT_PROVIDER_SGNR, as far as its certificate chain.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderSigner
    {
        public uint Size;
        public uint VerifyAsOfLow;
        public uint VerifyAsOfHigh;
        public uint CertCount;
        public IntPtr CertChain;
    }

    // CRYPT_PROVIDER_CERT, as far as its certificate.
    [StructLayout(LayoutKind.Sequential)]
    private struct ProviderCert
    {
        public uint Size;
        public IntPtr Cert;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [LibraryImport("wintrust.dll")]
    private static partial int WinVerifyTrust(IntPtr window, in Guid action, ref WinTrustData data);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperProvDataFromStateData(IntPtr state);

    [LibraryImport("wintrust.dll")]
    private static partial IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint signer, int counterSigner, uint counterSignerIndex);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PrerequisiteList))]
internal sealed partial class PrerequisitesJson : JsonSerializerContext;
