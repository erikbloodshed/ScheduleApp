using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// UndoKeys registers Ctrl+Z and Ctrl+Y with the document. A screen left before the page had registered them (a quick
/// Back, the Vim keys' gt) used to keep them registered for the life of the page: every later Ctrl+Z took the cursor out of
/// its field and called a reference already let go of.
/// </summary>
public class UndoKeysTests
{
    private sealed class Screen : IUndoScreen
    {
        public bool IsEditPending { get; set; }

        public int FormVersion => 0;

        public void BeginUndoStep()
        {
        }

        public void EndUndoStep()
        {
        }

        public bool TryUndo() => false;

        public bool TryRedo() => false;
    }

    [Test]
    public async Task Keys_registered_after_their_screen_was_left_are_unregistered_at_once()
    {
        await using var context = AppServices.NewContext();
        var page = new SlowPage("tinapayan.registerUndoKeys");
        context.Services.AddSingleton<IJSRuntime>(page);

        context.ShowAndLeave<UndoKeys>(keys => keys
            .Add(k => k.Screen, new Screen())
            .Add(k => k.Redraw, () => Task.CompletedTask));
        var registration = new Registration();
        page.Answer.SetResult(registration);

        await registration.LetGo.WaitAsync(TimeSpan.FromSeconds(10));
        registration.Calls.Should().Equal(["dispose"], "the page's keys are unregistered, not only the reference let go of");
    }
}
