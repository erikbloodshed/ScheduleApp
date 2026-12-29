using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.Components.Files;

/// <summary>Has the user choose a workbook to bring in, or where to save one.</summary>
public sealed class WorkbookDialogs(IFileDialogs dialogs)
{
    private const string Extension = ".xlsx";

    /// <summary>What <paramref name="read"/> makes of the workbook chosen; null when none was. One open in Excel is read all the same.</summary>
    public async Task<T?> ReadAsync<T>(Func<Stream, T> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(read);
        if (await dialogs.ChooseFileToOpenAsync([Extension], ExcelWorkbook.Kind) is not { } path)
        {
            return null;
        }

        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            return read(file);
        }
        catch (Exception exception) when (exception is not (BusinessRuleException or OutOfMemoryException))
        {
            throw new BusinessRuleException($"{Path.GetFileName(path)} couldn't be read as an Excel workbook: {exception.Message}");
        }
    }

    /// <summary>Saves a workbook where the user says: its path, or null when they cancelled.</summary>
    public async Task<string?> SaveAsync(string name, Func<byte[]> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        return await dialogs.ChooseSaveFileAsync(FileNameOf(name, Extension), ExcelWorkbook.Kind) is { } path ? await WriteAsync(path, build()) : null;
    }

    /// <summary>A file's name, with a dash for what Windows won't have in one.</summary>
    public static string FileNameOf(string name, string extension)
    {
        ArgumentNullException.ThrowIfNull(name);
        return string.Concat(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)) + extension;
    }

    private static async Task<string> WriteAsync(string path, byte[] workbook)
    {
        try
        {
            await File.WriteAllBytesAsync(path, workbook);
            return path;
        }
        catch (IOException)
        {
            throw new BusinessRuleException($"{Path.GetFileName(path)} couldn't be written. If it's open in Excel, close it first.");
        }
    }
}
