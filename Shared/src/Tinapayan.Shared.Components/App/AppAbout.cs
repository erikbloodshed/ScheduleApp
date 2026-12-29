using System.Runtime.InteropServices;
using Tinapayan.Shared.Core.Interfaces;

namespace Tinapayan.Shared.Components.App;

/// <summary>Something the app runs on whose version only its window can tell: WebView2.</summary>
public sealed record RuntimeVersion(string Name, string Version);

/// <summary>About's card on the app itself: which build, where it's installed, and what it runs on.</summary>
/// <param name="app">Which app it is.</param>
/// <param name="logsFolder">Where it keeps its log.</param>
/// <param name="runtimes">What the window adds to .NET and Windows.</param>
public sealed class AppAbout(AppIdentity app, string logsFolder, IEnumerable<RuntimeVersion> runtimes) : IAboutPart
{
    public string Title => app.Name;

    public IReadOnlyList<AboutFact> Known =>
    [
        new("Version", AppVersion.Current),
        new("Computer", Environment.MachineName),
        new("Windows", $"{Environment.OSVersion.Version} ({RuntimeInformation.OSArchitecture})"),
        new(".NET", Environment.Version.ToString()),
        .. runtimes.Select(runtime => new AboutFact(runtime.Name, runtime.Version)),
        new("Folder", Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)),
        new("Logs", logsFolder),
    ];
}
