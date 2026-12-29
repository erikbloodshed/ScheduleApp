using System.Text.Json;
using System.Text.Json.Serialization;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.All;

/// <summary>An app as installer/apps.json says it: its name, and what its own setup is told of where the shop's data is.</summary>
/// <param name="About">What it's for, beside its name: "recipes and costing".</param>
/// <param name="MsiUpgradeCode">The upgrade code of the MSI that may have installed it, before its setup did.</param>
/// <param name="Here">The data on this PC, for it alone.</param>
/// <param name="HereForOthers">The data on this PC, for the shop's other PCs too.</param>
/// <param name="OtherPc">The data on another PC, whose name takes the place of <c>{pc}</c>.</param>
internal sealed record AppListed(string Name, string About, string MsiUpgradeCode, IReadOnlyList<string> Here, IReadOnlyList<string> HereForOthers, IReadOnlyList<string> OtherPc)
{
    /// <summary>Its setup's switches for where the data is.</summary>
    public IReadOnlyList<string> Switches(DataPlace place) => place.Place switch
    {
        DatabasePlace.ThisPc => Here,
        DatabasePlace.ThisPcForOthers => HereForOthers,
        _ => [.. OtherPc.Select(part => part.Replace("{pc}", place.Pc, StringComparison.Ordinal))],
    };
}

/// <summary>The apps, in the order they're installed: one the others read comes before them.</summary>
internal sealed record AppList(IReadOnlyList<AppListed> Apps)
{
    public const string FileName = "apps.json";

    public static AppList Read(Stream json) => JsonSerializer.Deserialize(json, AppListJson.Default.AppList) ?? throw new JsonException("No apps.");
}

/// <summary>Where the shop's data is: on this PC, or on another, by its name.</summary>
internal sealed record DataPlace(DatabasePlace Place, string? Pc = null);

/// <summary>An app's setup as this one carries it: the app, the setup's version, and the file.</summary>
internal sealed record AppSetup(AppListed App, string Version, PayloadFile File)
{
    /// <summary>The part of what this setup carries that holds the list and the apps' setups.</summary>
    public const string Part = "setups";

    /// <summary>The setups carried for <paramref name="list"/>, each named &lt;app&gt;-Setup-&lt;version&gt;.exe; one missing is a setup built wrong.</summary>
    public static IReadOnlyList<AppSetup> In(PayloadManifest manifest, AppList list) =>
    [
        .. list.Apps.Select(app =>
        {
            var (before, after) = ($"{app.Name}-Setup-", ".exe");
            var file = manifest.Files.SingleOrDefault(file => file.Part == Part && file.Path.StartsWith(before, StringComparison.Ordinal) && file.Path.EndsWith(after, StringComparison.Ordinal))
                ?? throw new DamagedSetupException($"This setup carries none of {app.Name}'s: it wasn't built as Build-AllSetup makes it.");
            return new AppSetup(app, file.Path[before.Length..^after.Length], file);
        }),
    ];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppList))]
internal sealed partial class AppListJson : JsonSerializerContext;
