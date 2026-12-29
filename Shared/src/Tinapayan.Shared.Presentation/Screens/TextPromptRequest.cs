namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>
/// What a screen asks the Prompts dialog to show: its heading, its box's label, the text the box starts with (selected,
/// so typing replaces it), an optional line under the heading saying more, and whether the box hides what's typed, as a
/// password's does.
/// </summary>
public sealed record TextPromptRequest(string Title, string Label, string InitialValue, string? Message = null, bool Password = false);
