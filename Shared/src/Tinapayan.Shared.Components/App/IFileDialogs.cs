namespace Tinapayan.Shared.Components.App;

/// <summary>
/// The computer's own file dialogs, in place of a web app's downloads and uploads: Save, Open and folder dialogs, which
/// the screen states' interactions ask for, and File Explorer. Each dialog answers with a path, or null when cancelled. The
/// MAUI app gives Windows' (Platforms/Windows).
/// </summary>
public interface IFileDialogs
{
    /// <summary>Where to save a file, suggesting <paramref name="fileName"/>; a file of the same kind, by its extension.</summary>
    /// <param name="kind">What the file is, for the dialog's list of kinds ("Excel workbook").</param>
    Task<string?> ChooseSaveFileAsync(string fileName, string kind);

    /// <summary>A file to open, of the kind <paramref name="extensions"/> name ([".backup"], or [".png", ".jpg"]).</summary>
    Task<string?> ChooseFileToOpenAsync(IReadOnlyList<string> extensions, string kind);

    Task<string?> ChooseFolderAsync();

    /// <summary>Opens <paramref name="folder"/>, which exists, in a File Explorer window of its own, and returns at once.</summary>
    void ShowFolder(string folder);
}

public static class FileDialogsExtensions
{
    /// <summary>Asks where to save <paramref name="content"/> and saves it there: the path, or null when cancelled.</summary>
    public static async Task<string?> SaveAsync(this IFileDialogs dialogs, string fileName, string kind, ReadOnlyMemory<byte> content)
    {
        var path = await dialogs.ChooseSaveFileAsync(fileName, kind);
        if (path is not null)
        {
            await File.WriteAllBytesAsync(path, content);
        }

        return path;
    }
}
