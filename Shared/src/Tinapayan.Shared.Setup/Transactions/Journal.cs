using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>What a journal record says happened.</summary>
public enum JournalEvent
{
    /// <summary>The install started: which setup, and where its copy of itself is, to roll back with.</summary>
    Started,

    /// <summary>A step is about to change the PC: how to put it back, and what to drop once the install is done.</summary>
    StepBegun,

    /// <summary>A step finished.</summary>
    StepDone,

    /// <summary>A step was put back, on a rollback.</summary>
    StepUndone,

    /// <summary>Every step finished: from here the install is kept, and only its cleanup is left.</summary>
    Committing,
}

/// <summary>A line of the journal.</summary>
/// <param name="Format">The journal's format, so a later setup knows one it can read.</param>
/// <param name="Step">The step's place in the install, from 0.</param>
/// <param name="Writer">On <see cref="JournalEvent.Started"/>: the setup's version and the path of its copy of itself.</param>
public sealed record JournalRecord(
    int Format,
    long Seq,
    DateTimeOffset At,
    JournalEvent Event,
    int? Step = null,
    string? Title = null,
    IReadOnlyList<UndoAction>? Undo = null,
    IReadOnlyList<CommitAction>? Commit = null,
    string? Writer = null);

/// <summary>The journal is from a setup of another format than this one's, or it's damaged: this setup can't roll it back.</summary>
public sealed class JournalUnreadableException(string message) : Exception(message);

/// <summary>
/// The install's write-ahead journal (the repository's docs/adr/0003): one JSON line per record, each written through to the disk before
/// what it announces is done, so after a power cut the journal says at least what was started. A line cut short by the
/// cut can only be the last one: it's left out as it's read, and cut away before the next record is written, which would
/// otherwise join it and leave a damaged line in the middle, one no setup could read again.
/// </summary>
public sealed class Journal(string path)
{
    /// <summary>2 since the apps share it: format 1 was two, as RMS's and MMS's setups each kept a registry key their own way.</summary>
    public const int Format = 2;

    private long seq;

    public string Path { get; } = path;

    public bool Exists => File.Exists(Path);

    public JournalRecord Append(JournalEvent journalEvent, int? step = null, string? title = null,
        IReadOnlyList<UndoAction>? undo = null, IReadOnlyList<CommitAction>? commit = null, string? writer = null)
    {
        var record = new JournalRecord(Format, ++seq, DateTimeOffset.Now, journalEvent, step, title, undo, commit, writer);
        var line = JsonSerializer.Serialize(record, JournalJson.Default.JournalRecord) + "\n";
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        using var file = new FileStream(Path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.WriteThrough);
        CutTornLine(file);
        file.Seek(0, SeekOrigin.End);
        file.Write(Encoding.UTF8.GetBytes(line));
        file.Flush(flushToDisk: true);
        return record;
    }

    // Every record ends its line, so a journal that doesn't end in one was cut short as its last record was written.
    private static void CutTornLine(FileStream file)
    {
        if (file.Length == 0)
        {
            return;
        }

        file.Position = file.Length - 1;
        if (file.ReadByte() == '\n')
        {
            return;
        }

        var bytes = new byte[file.Length];
        file.Position = 0;
        file.ReadExactly(bytes);
        file.SetLength(Array.LastIndexOf(bytes, (byte)'\n') + 1);
        file.Flush(flushToDisk: true);
    }

    /// <summary>The journal's records; none when there's no journal.</summary>
    public IReadOnlyList<JournalRecord> Read()
    {
        if (!Exists)
        {
            return [];
        }

        var lines = File.ReadAllText(Path, Encoding.UTF8).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var records = new List<JournalRecord>(lines.Length);
        for (var i = 0; i < lines.Length; i++)
        {
            JournalRecord? record;
            try
            {
                record = JsonSerializer.Deserialize(lines[i], JournalJson.Default.JournalRecord);
            }
            catch (JsonException) when (i == lines.Length - 1)
            {
                // The line a power cut stopped half-written: what it would have said wasn't done.
                break;
            }
            catch (JsonException damaged)
            {
                throw new JournalUnreadableException($"Setup's journal, {Path}, is damaged at line {i + 1}: {damaged.Message}");
            }

            if (record is null || record.Format != Format)
            {
                throw new JournalUnreadableException(
                    $"Setup's journal, {Path}, was written by another version of setup ({record?.Writer ?? records.FirstOrDefault()?.Writer ?? "unknown"}): run that setup to finish it.");
            }

            records.Add(record);
        }

        seq = records.Count == 0 ? 0 : records[^1].Seq;
        return records;
    }

    public void Delete()
    {
        if (Exists)
        {
            File.Delete(Path);
        }
    }
}

/// <summary>The journal's JSON, made as it's built: setup is compiled ahead of time (the repository's docs/adr/0003).</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JournalRecord))]
internal sealed partial class JournalJson : JsonSerializerContext;
