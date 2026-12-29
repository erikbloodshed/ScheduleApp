using System.Security.Cryptography;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Postgres;

/// <summary>
/// The backups the app took for this Windows user, each by its file name and the SHA-256 of what pg_dump wrote, kept in
/// the user's view state (<see cref="IViewStateStore"/>), which no other Windows user can write. Restoring a file runs
/// whatever SQL it holds, and the backups folder, private to this user since 2026-12-12 (BackupFolder), was open to every
/// Windows user before, and an administrator can still write to it, so the weekly proof, which restores a backup with
/// nobody asking, only restores one this records, and only as it was written (DatabaseBackups.ProveAsync). A file put
/// there by hand, or one changed since, isn't proved.
/// </summary>
/// <param name="store">The user's view state.</param>
/// <param name="folder">The backups folder: an entry whose file has gone from it is dropped as the next is recorded.</param>
public sealed class TakenBackups(IViewStateStore store, string folder)
{
    /// <summary>The view state key the record is kept under: one "name|SHA-256" a backup.</summary>
    public const string Key = "backups-taken";

    /// <summary>Records <paramref name="path"/>, just written, as a backup the app took, with the hash of what it holds.</summary>
    public void Record(string path)
    {
        var name = Path.GetFileName(path);
        var hash = HashOf(path);
        store.WriteList(Key, [
            .. Entries().Where(entry => entry.Name != name && File.Exists(Path.Combine(folder, entry.Name))).Select(entry => $"{entry.Name}|{entry.Hash}"),
            $"{name}|{hash}",
        ]);
    }

    /// <summary>Whether the app recorded taking the backup named <paramref name="fileName"/>.</summary>
    public bool Has(string fileName) => Entries().Any(entry => entry.Name == fileName);

    /// <summary>Whether <paramref name="path"/> holds what the backup of its name held when the app took it.</summary>
    public bool IsAsTaken(string fileName, string path) =>
        Entries().FirstOrDefault(entry => entry.Name == fileName) is { } entry
        && string.Equals(entry.Hash, HashOf(path), StringComparison.Ordinal);

    private static string HashOf(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private IEnumerable<(string Name, string Hash)> Entries() =>
        (store.ReadList(Key) ?? [])
            .Select(line => line.Split('|'))
            .Where(parts => parts is [{ Length: > 0 }, { Length: > 0 }])
            .Select(parts => (parts[0], parts[1]));
}
