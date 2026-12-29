using Microsoft.AspNetCore.Components;

namespace Tinapayan.Shared.Components.Tests.Fixtures;

/// <summary>Waiting for what a component does without being drawn again.</summary>
internal static class Eventually
{
    /// <summary>
    /// Waits until <paramref name="assertion"/> passes, asked on the component's dispatcher every few milliseconds. bUnit's
    /// WaitForAssertion looks again only as the component is drawn, which a move of the address or a read that failed doesn't do: one that came just after it looked was waited for until the time ran out.
    /// </summary>
    public static async Task EventuallyAsync<T>(this IRenderedComponent<T> component, Action assertion)
        where T : IComponent
    {
        var started = TimeProvider.System.GetTimestamp();
        while (true)
        {
            try
            {
                await component.InvokeAsync(assertion);
                return;
            }
            catch (AwesomeAssertions.Execution.AssertionFailedException) when (TimeProvider.System.GetElapsedTime(started) < BunitContext.DefaultWaitTimeout)
            {
                await Task.Delay(5);
            }
        }
    }
}
