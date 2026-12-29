namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>
/// The folder and file operations setup's steps and undos share: a folder taken away whatever its files' attributes, and a
/// rename tried again while another program (an antivirus, the search indexer) holds a file in it for a moment.
/// </summary>
internal static class FileOperations
{
    public static void DeleteFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(path, recursive: true);
    }

    /// <summary>A folder renamed, on the same disk (instant), tried again after each wait while something holds it.</summary>
    public static void MoveFolder(string from, string to, IReadOnlyList<TimeSpan> retryDelays) =>
        Retry(() => Directory.Move(from, to), retryDelays);

    public static void Retry(Action action, IReadOnlyList<TimeSpan> retryDelays)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException && attempt < retryDelays.Count)
            {
                Thread.Sleep(retryDelays[attempt]);
            }
        }
    }
}
