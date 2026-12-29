using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Payloads;

/// <summary>A file setup carries: its part (app, API, scripts, prerequisites), its path in it, its size and SHA-256.</summary>
public sealed record PayloadFile(string Part, string Path, long Length, string Sha256);

/// <summary>What setup carries: its version, and every file with its hash.</summary>
public sealed record PayloadManifest(int Format, string Version, IReadOnlyList<PayloadFile> Files);

/// <summary>
/// What setup carries (the repository's docs/adr/0003): a zip of the app, the app's API, the scripts (and with -Offline the prerequisites),
/// appended to setup's own exe, with a manifest of every file's SHA-256 inside it and, at the very end, where the zip
/// is and its SHA-256. A setup file cut short or changed is refused before anything is unpacked from it.
/// </summary>
public static class Payload
{
    public const string App = "app";
    public const string Service = "service";
    public const string Scripts = "scripts";
    public const string Prerequisites = "prerequisites";

    private const int Format = 1;
    private const string ManifestName = "manifest.json";

    // The trailer: the zip's offset and length, its SHA-256, then the mark that says there's a payload.
    private const int TrailerLength = 8 + 8 + 32 + 8;
    private static ReadOnlySpan<byte> Mark => "TRMSPAY1"u8;

    /// <summary>
    /// Why a setup of these folders wouldn't install <paramref name="app"/>, or null: one without the app's exe, or its service's, puts
    /// the install back as it was once Windows can't find the file, so it's never made.
    /// </summary>
    public static string? Missing(AppDescription app, IReadOnlyList<(string Part, string Folder)> parts)
    {
        bool Has(string part, string exe) => parts.Any(p => p.Part == part && File.Exists(System.IO.Path.Combine(p.Folder, exe)));

        return !Has(App, app.Exe) ? $"{app.Name}'s {app.Exe} isn't in what was given to pack (--app)."
            : app.Service is { } service && !Has(Service, service.Exe)
                ? $"The {service.Title}'s {service.Exe} isn't in what was given to pack (--service-files), and {app.Name}'s setup installs it: build it with {app.Name}'s scripts\\Build-Installer.ps1."
            : null;
    }

    /// <summary>Writes <paramref name="stub"/> (setup's exe as built) with the folders' files appended, into <paramref name="output"/>.</summary>
    public static PayloadManifest Write(string stub, IReadOnlyList<(string Part, string Folder)> parts, string version, string output)
    {
        var zipFile = output + ".zip";
        var files = new List<PayloadFile>();
        using (var zipStream = File.Create(zipFile))
        using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Create))
        {
            foreach (var (part, folder) in parts)
            {
                foreach (var path in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    var relative = System.IO.Path.GetRelativePath(folder, path).Replace('\\', '/');
                    var entry = zip.CreateEntry($"{part}/{relative}", CompressionLevel.Optimal);
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    using (var from = File.OpenRead(path))
                    using (var to = entry.Open())
                    {
                        var buffer = new byte[81920];
                        int read;
                        while ((read = from.Read(buffer)) > 0)
                        {
                            hash.AppendData(buffer, 0, read);
                            to.Write(buffer, 0, read);
                        }
                    }

                    files.Add(new PayloadFile(part, relative, new FileInfo(path).Length, Convert.ToHexString(hash.GetHashAndReset())));
                }
            }

            var manifest = new PayloadManifest(Format, version, files);
            using var manifestStream = zip.CreateEntry(ManifestName, CompressionLevel.Optimal).Open();
            JsonSerializer.Serialize(manifestStream, manifest, PayloadJson.Default.PayloadManifest);
        }

        File.Copy(stub, output, overwrite: true);
        using (var exe = new FileStream(output, FileMode.Append, FileAccess.Write))
        {
            var offset = exe.Position;
            byte[] zipHash;
            using (var zipStream = File.OpenRead(zipFile))
            {
                zipHash = SHA256.HashData(zipStream);
                zipStream.Position = 0;
                zipStream.CopyTo(exe);
            }

            Span<byte> trailer = stackalloc byte[TrailerLength];
            BinaryPrimitives.WriteInt64LittleEndian(trailer, offset);
            BinaryPrimitives.WriteInt64LittleEndian(trailer[8..], exe.Position - offset);
            zipHash.CopyTo(trailer[16..]);
            Mark.CopyTo(trailer[48..]);
            exe.Write(trailer);
        }

        File.Delete(zipFile);
        return new PayloadManifest(Format, version, files);
    }

    /// <summary>What <paramref name="exe"/> carries, checked whole; a <see cref="DamagedSetupException"/> when it isn't.</summary>
    public static PayloadReader Open(string exe)
    {
        var file = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            Span<byte> trailer = stackalloc byte[TrailerLength];
            if (file.Length >= TrailerLength)
            {
                file.Seek(-TrailerLength, SeekOrigin.End);
                file.ReadExactly(trailer);
            }

            if (file.Length < TrailerLength || !trailer[48..].SequenceEqual(Mark))
            {
                throw new DamagedSetupException($"{exe} carries nothing to install: it isn't a setup as Build-Installer makes it.");
            }

            var offset = BinaryPrimitives.ReadInt64LittleEndian(trailer);
            var length = BinaryPrimitives.ReadInt64LittleEndian(trailer[8..]);
            if (offset < 0 || length <= 0 || offset + length != file.Length - TrailerLength)
            {
                throw Damaged(exe);
            }

            var zipRegion = new SubStream(file, offset, length);
            if (!SHA256.HashData(zipRegion).AsSpan().SequenceEqual(trailer[16..48]))
            {
                throw Damaged(exe);
            }

            zipRegion.Position = 0;
            var zip = new ZipArchive(zipRegion, ZipArchiveMode.Read, leaveOpen: false);
            using var manifestStream = (zip.GetEntry(ManifestName) ?? throw Damaged(exe)).Open();
            var manifest = JsonSerializer.Deserialize(manifestStream, PayloadJson.Default.PayloadManifest) ?? throw Damaged(exe);
            return new PayloadReader(zip, manifest);
        }
        catch (Exception failure) when (failure is InvalidDataException or JsonException or EndOfStreamException)
        {
            file.Dispose();
            throw Damaged(exe);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static DamagedSetupException Damaged(string exe) =>
        new($"{exe} is damaged: what it carries isn't what was put in it. Download it, or copy it, again.");
}

/// <summary>What a setup carries, open: its manifest, and its files as an install's (<see cref="Source"/>).</summary>
public sealed class PayloadReader(ZipArchive zip, PayloadManifest manifest) : IDisposable
{
    public PayloadManifest Manifest { get; } = manifest;

    /// <summary>
    /// The parts' files where an install puts them: the app's in its folder, the app's API's in a folder of its own, the scripts in
    /// Scripts.
    /// Each is read from the zip as it's staged, and checked against its SHA-256 there.
    /// </summary>
    public IFileSource Source(string serviceFolder, params string[] parts) => new PayloadSource(
    [
        .. Manifest.Files.Where(file => parts.Contains(file.Part)).Select(file => new SourceFile(
            InstallPath(file, serviceFolder), file.Length, file.Sha256,
            () => (zip.GetEntry($"{file.Part}/{file.Path}") ?? throw new DamagedSetupException($"{file.Part}/{file.Path} is missing from setup.")).Open())),
    ]);

    /// <summary>A part's file written to a folder (a prerequisite's installer), checked against its SHA-256.</summary>
    public async Task ExtractAsync(PayloadFile file, string path, CancellationToken ct)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        await using (var from = (zip.GetEntry($"{file.Part}/{file.Path}") ?? throw new DamagedSetupException($"{file.Path} is missing from setup.")).Open())
        await using (var to = File.Create(path))
        {
            await from.CopyToAsync(to, ct).ConfigureAwait(false);
        }

        await using var written = File.OpenRead(path);
        if (!string.Equals(Convert.ToHexString(await SHA256.HashDataAsync(written, ct).ConfigureAwait(false)), file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new DamagedSetupException($"{file.Path} didn't come out of setup as it went in: the setup file is damaged.");
        }
    }

    private static string InstallPath(PayloadFile file, string serviceFolder) => file.Part switch
    {
        Payload.Service => System.IO.Path.Combine(serviceFolder, file.Path.Replace('/', '\\')),
        Payload.Scripts => System.IO.Path.Combine("Scripts", file.Path.Replace('/', '\\')),
        _ => file.Path.Replace('/', '\\'),
    };

    public void Dispose() => zip.Dispose();

    private sealed class PayloadSource(IReadOnlyList<SourceFile> files) : IFileSource
    {
        public IReadOnlyList<SourceFile> Files => files;
    }
}

/// <summary>A window on part of a stream: the zip inside setup's exe, read as if it were a file of its own.</summary>
internal sealed class SubStream(Stream inner, long offset, long length) : Stream
{
    private long position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => length;

    public override long Position
    {
        get => position;
        set => position = Math.Clamp(value, 0, length);
    }

    public override int Read(byte[] buffer, int offset1, int count) => Read(buffer.AsSpan(offset1, count));

    public override int Read(Span<byte> buffer)
    {
        var left = length - position;
        if (left <= 0)
        {
            return 0;
        }

        inner.Position = offset + position;
        var read = inner.Read(buffer[..(int)Math.Min(buffer.Length, left)]);
        position += read;
        return read;
    }

    public override long Seek(long offset1, SeekOrigin origin)
    {
        Position = origin switch
        {
            SeekOrigin.Begin => offset1,
            SeekOrigin.Current => position + offset1,
            _ => length + offset1,
        };
        return position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset1, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PayloadManifest))]
internal sealed partial class PayloadJson : JsonSerializerContext;
