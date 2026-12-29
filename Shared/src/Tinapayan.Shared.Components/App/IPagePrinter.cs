using Microsoft.JSInterop;

namespace Tinapayan.Shared.Components.App;

/// <summary>
/// Prints the window's page, which print.css lays out as the printout alone, through the computer's print dialog.
/// </summary>
public interface IPagePrinter
{
    Task PrintAsync();
}

/// <summary>
/// The web view's own print dialog (window.print), which Windows' WebView2 has.
/// </summary>
public sealed class WebViewPagePrinter(IJSRuntime js) : IPagePrinter
{
    public async Task PrintAsync() => await js.InvokeVoidAsync("tinapayan.print");
}
