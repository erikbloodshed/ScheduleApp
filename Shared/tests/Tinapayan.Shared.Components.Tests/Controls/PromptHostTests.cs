using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>The Prompts dialog's box: a name shows what's typed, and a password, as Start Over asks one, hides it.</summary>
public class PromptHostTests
{
    [Test]
    [Arguments(false, "text")]
    [Arguments(true, "password")]
    public async Task A_password_prompt_hides_what_is_typed_and_a_name_prompt_shows_it(bool password, string type)
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskAsync(new TextPromptRequest("Start Over", "Password", string.Empty, "And the app's password.", Password: password));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").GetAttribute("type").Should().Be(type));
        prompts.Answer(null);
        (await answer).Should().BeNull();
    }

    [Test]
    public async Task A_choice_prompt_with_a_number_shows_its_box_at_the_starting_figure_and_OK_answers_the_number_typed()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskChoiceAsync(new ChoicePromptRequest(
            "Make In-House Ingredient", "Name", "Custard", "Category", ["In-House"], 0, null, new ChoicePromptNumber("Weight Loss %", 3m, 0m, 99.99m)));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-number").GetAttribute("value").Should().Be("3.00"));
        await host.Find("#prompt-number").InputAsync(new Microsoft.AspNetCore.Components.ChangeEventArgs { Value = "7.5" });
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        (await answer).Should().Be(new ChoicePromptResult("Custard", 0, 7.5m));
    }

    [Test]
    public async Task A_choice_prompt_without_a_number_has_no_number_box_and_answers_none()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var host = context.Render<PromptHost>();
        var prompts = context.Services.GetRequiredService<Prompts>();

        var answer = prompts.AskChoiceAsync(new ChoicePromptRequest("Move to In-House", "Name", "Custard", "Category", ["In-House"], 0));

        await host.WaitForAssertionAsync(() => host.Find("#prompt-text").Should().NotBeNull());
        host.FindAll("#prompt-number").Should().BeEmpty();
        await host.FindAll("button").Single(b => b.TextContent.Trim() == "OK").ClickAsync(new());

        (await answer).Should().Be(new ChoicePromptResult("Custard", 0));
    }
}
