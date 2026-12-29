using AwesomeAssertions;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>SaveButton: a screen's Save, whose tooltip says Ctrl+S, and what the key runs.</summary>
public class SaveButtonTests
{
    [Test]
    [Arguments(null, null, "Save (Ctrl+S)")]
    [Arguments(null, "Save Draft", "Save Draft (Ctrl+S)")]
    [Arguments("Save", null, "Ctrl+S")]
    [Arguments("Save", "Saves rates only", "Saves rates only (Ctrl+S)")]
    public async Task Its_tooltip_says_the_key(string? label, string? tooltip, string shown)
    {
        await using var context = AppServices.NewContext();

        var button = context.Render<SaveButton>(parameters => parameters
            .Add(b => b.Command, ScreenCommand.Of(() => { })).Add(b => b.Label, label).Add(b => b.Tooltip, tooltip));

        button.Find("button").GetAttribute("data-title").Should().Be(shown);
    }

    [Test]
    public async Task The_page_is_told_the_class_its_button_has()
    {
        await using var context = AppServices.NewContext();

        var button = context.Render<SaveButton>(parameters => parameters.Add(b => b.Command, ScreenCommand.Of(() => { })));

        var key = context.JSInterop.VerifyInvoke("tinapayan.registerSaveKey").Arguments[1].Should().BeOfType<string>().Subject;
        button.Find("button").ClassList.Should().Contain(["save-key", key]);
    }

    [Test]
    [Arguments(SaveScope.Row, "saves-row")]
    [Arguments(SaveScope.Card, "saves-card")]
    public async Task A_rows_or_cards_own_Save_says_so_to_the_page(SaveScope scope, string marked)
    {
        await using var context = AppServices.NewContext();

        var button = context.Render<SaveButton>(parameters => parameters.Add(b => b.Command, ScreenCommand.Of(() => { })).Add(b => b.For, scope));

        button.Find("button").ClassList.Should().Contain(["save-key", marked]);
    }

    [Test]
    [Arguments(true, 1)]
    [Arguments(false, 0)]
    public async Task The_key_saves_only_when_a_click_would(bool canSave, int saved)
    {
        await using var context = AppServices.NewContext();
        var saves = 0;
        var button = context.Render<SaveButton>(parameters => parameters.Add(b => b.Command, ScreenCommand.Of(() => saves++, () => canSave)));

        await button.InvokeAsync(button.Instance.SaveFromKeyAsync);

        saves.Should().Be(saved);
    }

    [Test]
    public async Task The_key_isnt_done_until_the_save_is()
    {
        await using var context = AppServices.NewContext();
        var saving = new TaskCompletionSource();
        var button = context.Render<SaveButton>(parameters => parameters.Add(b => b.Command, new ScreenCommand(() => saving.Task)));

        var pressed = button.InvokeAsync(button.Instance.SaveFromKeyAsync);
        pressed.IsCompleted.Should().BeFalse("the page puts the cursor back once it's done");

        saving.SetResult();
        await pressed;
    }
}
