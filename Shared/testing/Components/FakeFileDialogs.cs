using Tinapayan.Shared.Components.App;

namespace Tinapayan.Shared.Testing.Components;

/// <summary>The file dialogs for a test: Save answers with <see cref="SaveAnswer"/> and remembers what it suggested.</summary>
public sealed class FakeFileDialogs : IFileDialogs
{
    /// <summary>Where the user chooses to save; null cancels the dialog.</summary>
    public string? SaveAnswer { get; set; }

    public List<(string FileName, string Kind)> SavesAsked { get; } = [];

    public Task<string?> ChooseSaveFileAsync(string fileName, string kind)
    {
        SavesAsked.Add((fileName, kind));
        return Task.FromResult(SaveAnswer);
    }

    /// <summary>The file the user chooses to open; null cancels the dialog.</summary>
    public string? OpenAnswer { get; set; }

    public List<(IReadOnlyList<string> Extensions, string Kind)> OpensAsked { get; } = [];

    public Task<string?> ChooseFileToOpenAsync(IReadOnlyList<string> extensions, string kind)
    {
        OpensAsked.Add((extensions, kind));
        return Task.FromResult(OpenAnswer);
    }

    public Task<string?> ChooseFolderAsync() => throw new NotSupportedException();

    public void ShowFolder(string folder) => throw new NotSupportedException();
}
