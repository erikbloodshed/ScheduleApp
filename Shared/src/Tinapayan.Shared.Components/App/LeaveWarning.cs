using Microsoft.JSInterop;

namespace Tinapayan.Shared.Components.App;

/// <summary>The web view's own question before the page reloads, on while a form holds unsaved changes (app.js).</summary>
internal static class LeaveWarning
{
    public static async Task SetAsync(IJSRuntime browser, bool on)
    {
        try
        {
            await browser.InvokeVoidAsync("tinapayan.setLeaveWarning", on);
        }
        catch (JSDisconnectedException)
        {
            // The page has gone, a reload taking it away: there's nothing left to warn.
        }
        catch (InvalidOperationException)
        {
            // A component rendered without a page to call (a test's, say).
        }
    }
}
