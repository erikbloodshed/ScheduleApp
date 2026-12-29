using System.Reflection;
using System.Text.Json;
using Microsoft.Playwright;
using Tinapayan.Shared.Components.Vim;

namespace Tinapayan.Shared.PageScripts.Tests.Fixtures;

/// <summary>
/// A page of its own, in a browser context of its own, holding the markup it's opened with (shaped as the components
/// draw it) with the app's own <c>app.js</c> and <c>vim.js</c> loaded over it, as the host page loads them. What the
/// scripts call back into C# goes to <c>window.dotNet</c>, a stand-in that records each call (<see cref="CallsAsync"/>) and
/// answers as <c>window.dotNetAnswers</c> says, by the method's name.
/// </summary>
public sealed class ScriptPage : IAsyncDisposable
{
    /// <summary>The C# side of the interop, in the page: each call recorded, each answer looked up by the method's name.</summary>
    private const string DotNetStandIn =
        """
        window.dotNetCalls = [];
        window.dotNetAnswers = {};
        window.dotNet = {
            invokeMethodAsync(name, ...args) {
                window.dotNetCalls.push({ name, args });
                const answer = window.dotNetAnswers[name];
                return Promise.resolve(typeof answer === "function" ? answer(...args) : answer);
            },
        };
        """;

    /// <summary>Where the page asks for the scripts an app serves at _content/, as it has no address of its own.</summary>
    private const string Address = "https://page.test/";

    private static readonly string SyncfusionScripts = typeof(ScriptPage).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == nameof(SyncfusionScripts)).Value!;

    private static readonly JsonSerializerOptions Interop = new(JsonSerializerDefaults.Web);

    /// <summary>A command list as an app's is, for the cheat sheet: what each does is C#'s, which the tests stand in for.</summary>
    private static readonly VimCommandLine Commands = new(
    [
        new("write", 1, VimCommandKind.Save, null, false, ":w", "Save"),
        new("products", 3, VimCommandKind.Screen, "products", false, ":products", "Products"),
    ]);

    private readonly IBrowserContext _context;

    /// <summary>What the page threw that nothing caught: a script's error, failing the test as it's closed.</summary>
    private readonly List<string> _errors;

    private ScriptPage(IBrowserContext context, IPage page, List<string> errors)
    {
        _context = context;
        Page = page;
        _errors = errors;
    }

    public IPage Page { get; }

    public IKeyboard Keyboard => Page.Keyboard;

    public static async Task<ScriptPage> OpenAsync(EdgeBrowser edge, string body)
    {
        var context = await edge.Browser.NewContextAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = 1200, Height = 900 } });
        try
        {
            var page = await context.NewPageAsync();
            List<string> errors = [];
            page.PageError += (_, error) =>
            {
                lock (errors)
                {
                    errors.Add(error);
                }
            };
            await page.SetContentAsync($"<!doctype html><html><head><meta charset=\"utf-8\"></head><body>{body}</body></html>");
            await page.AddScriptTagAsync(new PageAddScriptTagOptions { Content = DotNetStandIn });
            await page.AddScriptTagAsync(new PageAddScriptTagOptions { Path = ScriptPath("app.js") });
            await page.AddScriptTagAsync(new PageAddScriptTagOptions { Path = ScriptPath("vim.js") });

            // A script that threw as it ran (a syntax error, a name both declare at the top) is said here, rather than as
            // whatever its absence makes a test fail on.
            if (!await page.EvaluateAsync<bool>("typeof window.tinapayan === 'object' && typeof window.tinapayanVim === 'object'"))
            {
                throw new InvalidOperationException($"app.js or vim.js didn't load: {string.Join(" | ", errors)}");
            }

            return new ScriptPage(context, page, errors);
        }
        catch
        {
            await context.CloseAsync();
            throw;
        }
    }

    /// <summary>Gives the page the shared stylesheet, base.css, for what's placed or sized by it.</summary>
    public Task AddStylesAsync() => Page.AddStyleTagAsync(new PageAddStyleTagOptions { Path = ScriptPath("base.css") });

    /// <summary>Turns the Vim keys on with the app's own key table and command list, as the VimKeys component does.</summary>
    public async Task EnableVimKeysAsync()
    {
        var keys = JsonSerializer.Serialize(VimKeymap.ForPage(), Interop);
        var commands = JsonSerializer.Serialize(Commands.ForPage(), Interop);
        await Page.EvaluateAsync($"tinapayanVim.enable(window.dotNet, {keys}, {commands})");
    }

    /// <summary>The names of the C# methods the scripts have called so far, in order.</summary>
    public async Task<IReadOnlyList<string>> CallsAsync() => await Page.EvaluateAsync<string[]>("window.dotNetCalls.map(call => call.name)");

    /// <summary>What each call to <paramref name="method"/> so far was given, as JSON: "[0,2]", "[\"tree-cakes\"]".</summary>
    public async Task<IReadOnlyList<string>> CallsOfAsync(string method) =>
        await Page.EvaluateAsync<string[]>("name => window.dotNetCalls.filter(call => call.name === name).map(call => JSON.stringify(call.args))", method);

    /// <summary>
    /// A drag with the mouse, as a hand makes it: pressed at <paramref name="from"/>'s middle, moved in steps to
    /// <paramref name="to"/> (an element's middle, or a point), and let go there unless <paramref name="release"/> is false.
    /// </summary>
    public async Task DragAsync(string from, (float X, float Y) to, bool release = true)
    {
        var start = await MiddleOfAsync(from);
        await Page.Mouse.MoveAsync(start.X, start.Y);
        await Page.Mouse.DownAsync();
        await Page.Mouse.MoveAsync(to.X, to.Y, new MouseMoveOptions { Steps = 8 });
        if (release)
        {
            await Page.Mouse.UpAsync();
        }
    }

    public async Task<(float X, float Y)> MiddleOfAsync(string selector)
    {
        var box = await Page.Locator(selector).BoundingBoxAsync() ?? throw new InvalidOperationException($"{selector} isn't laid out.");
        return (box.X + box.Width / 2, box.Y + box.Height / 2);
    }

    public Task<T> EvaluateAsync<T>(string expression, object? argument = null) => Page.EvaluateAsync<T>(expression, argument);

    public Task EvaluateAsync(string expression, object? argument = null) => Page.EvaluateAsync(expression, argument);

    /// <summary>The id of the element with the cursor, or "" when it has none.</summary>
    public Task<string> FocusedIdAsync() => Page.EvaluateAsync<string>("document.activeElement?.id ?? ''");

    public Task<string> ValueOfAsync(string selector) => Page.InputValueAsync(selector);

    /// <summary>Closes the page, and fails the test if the page threw anything nothing caught while it ran.</summary>
    public async ValueTask DisposeAsync()
    {
        await _context.CloseAsync();
        lock (_errors)
        {
            if (_errors.Count > 0)
            {
                throw new InvalidOperationException($"The page threw: {string.Join(" | ", _errors)}");
            }
        }
    }

    /// <summary>
    /// Loads Syncfusion's base script and, through its loader, the scripts of the components named ("sfgrid"), as the apps'
    /// syncfusion.js does. The base script keeps something in the session's storage as it loads, which a page with no address
    /// has none of: an empty one stands in.
    /// </summary>
    public async Task LoadSyncfusionAsync(params string[] components)
    {
        await Page.RouteAsync($"{Address}_content/**", AnswerAsync);
        await Page.EvaluateAsync(
            $$"""
            async components => {
                Object.defineProperty(window, "sessionStorage", { value: { getItem: () => null, setItem() {}, removeItem() {} } });
                document.head.append(Object.assign(document.createElement("base"), { href: "{{Address}}" }));
                await import(`${document.baseURI}_content/Syncfusion.Blazor.Core/scripts/syncfusion-blazor-base.min.js`);
                await Promise.all(components.map(name => window.sfBlazor.loadDependencies(name)));
            }
            """,
            components);
    }

    /// <summary>What an app serves at _content/(package)/…: a script of one of Syncfusion's packages, or a shared one.</summary>
    private static Task AnswerAsync(IRoute route)
    {
        var parts = new Uri(route.Request.Url).Segments.Select(part => part.TrimEnd('/')).ToList();
        var file = parts[2].StartsWith("Syncfusion.", StringComparison.Ordinal)
            ? Path.Combine(SyncfusionScripts.Replace("*", parts[2], StringComparison.Ordinal), parts[^1])
            : ScriptPath(parts[^1]);

        // To the browser the page is from another place than the scripts, so they're let out to anyone.
        return File.Exists(file)
            ? route.FulfillAsync(new RouteFulfillOptions { Path = file, Headers = new Dictionary<string, string> { ["Access-Control-Allow-Origin"] = "*" } })
            : route.AbortAsync();
    }

    private static string ScriptPath(string name) => Path.Combine(AppContext.BaseDirectory, "Scripts", name);
}
