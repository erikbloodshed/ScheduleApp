namespace Tinapayan.Shared.Presentation.Screens;

/// <summary>
/// What a prompt with a name box and a picker under it shows (the Prompts dialog): its title, the box's
/// label and starting text, the picker's label, its choices and the one it starts on, an optional line saying more, and
/// an optional number box under the picker (<see cref="Number"/>).
/// </summary>
public sealed record ChoicePromptRequest(
    string Title,
    string Label,
    string InitialValue,
    string ChoiceLabel,
    IReadOnlyList<string> Choices,
    int InitialChoice,
    string? Message = null,
    ChoicePromptNumber? Number = null);

/// <summary>
/// A number box a choice prompt shows under its picker: its label, the figure it starts with, and the least and most it
/// takes. Left empty, it answers 0.
/// </summary>
public sealed record ChoicePromptNumber(string Label, decimal InitialValue, decimal Min, decimal Max);

/// <summary>
/// What was typed into a ChoicePromptRequest's box, never empty, the index of the choice picked, and the number typed
/// when the prompt had a number box (0 when it was left empty), or null when it had none.
/// </summary>
public sealed record ChoicePromptResult(string Text, int Choice, decimal? Number = null);
