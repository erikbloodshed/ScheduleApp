using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.Settings;

/// <summary>
/// A page of Settings whose fields are typed into and saved together: the page says what its fields hold
/// (<see cref="Fields"/>), how they're read and how they're written, and Save and Discard can run only while they hold
/// something else than was last read or written.
/// </summary>
public abstract class SettingsFormState : ScreenState, ISettingsForm
{
    /// <summary>What the fields held when last read or written; null until they've been read.</summary>
    private object? _saved;

    protected SettingsFormState(ILogger logger)
        : base(logger)
    {
        // Run as the page opens, and again when another PC has changed what it shows: what's being typed stays.
        LoadCommand = new ScreenCommand(() => HasUnsavedChanges ? Task.CompletedTask : LoadSafelyAsync(ReadAsSavedAsync));
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => CanSave);

        // Given up before what's saved is read, so a read that fails doesn't leave them there to be saved after all: nothing can
        // be until the page has been read again.
        DiscardCommand = new ScreenCommand(
            () => RunSafelyAsync(() =>
            {
                _saved = null;
                return ReadAsSavedAsync();
            }),
            () => HasUnsavedChanges);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand DiscardCommand { get; }

    /// <summary>Whether the fields hold something else than was last read or written. Nothing does before they've been read.</summary>
    public bool HasUnsavedChanges => _saved is not null && !_saved.Equals(Fields);

    /// <summary>What the page's fields hold now, as one value that equals another holding the same: a tuple of them.</summary>
    protected abstract object Fields { get; }

    /// <summary>Whether Save can run: while something has changed, unless the page's Save does more than save.</summary>
    protected virtual bool CanSave => HasUnsavedChanges;

    /// <summary>Puts what's saved in the fields.</summary>
    protected abstract Task ReadAsync();

    /// <summary>
    /// Writes what the fields hold as it's called, and says so; what it's refused for it throws. It leaves the fields alone:
    /// what's kept goes in them by <see cref="ShowAsKept"/>.
    /// </summary>
    protected abstract Task WriteAsync();

    /// <summary>Puts what was written in the fields as it's kept (a name tidied), unless they were typed in meanwhile.</summary>
    protected virtual void ShowAsKept()
    {
    }

    /// <summary>What the fields hold now is what's saved: for a page that saves before the rest of what its Save does.</summary>
    protected void MarkSaved()
    {
        _saved = Fields;
        RaisePropertyChanged(nameof(HasUnsavedChanges));
    }

    // What was typed while the save ran isn't saved: only what the fields held as it began is.
    private async Task SaveAsync()
    {
        var (written, savedBefore) = (Fields, _saved);
        await WriteAsync();
        if (!ReferenceEquals(_saved, savedBefore))
        {
            // The page said itself what's saved, before the rest of what its Save does.
            return;
        }

        if (written.Equals(Fields))
        {
            ShowAsKept();
            MarkSaved();
            return;
        }

        _saved = written;
        RaisePropertyChanged(nameof(HasUnsavedChanges));
    }

    private async Task ReadAsSavedAsync()
    {
        await ReadAsync();
        MarkSaved();
    }
}
