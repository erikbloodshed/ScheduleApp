using System.Text.RegularExpressions;
using System.Xml.Linq;
using AwesomeAssertions;

namespace Tinapayan.Shared.Core.Tests.Architecture;

/// <summary>
/// The shared projects stay the apps' to use and never the other way round (docs/adr/0001-shared-core.md): none references
/// an app's project or names an app, so what differs between them is passed in.
/// </summary>
public sealed partial class SharedCodeTests
{
    /// <summary>The shared projects each may reference. A project not here fails: its place is decided in an ADR first.</summary>
    private static readonly Dictionary<string, string[]> MayReference = new()
    {
        ["Tinapayan.Shared.Components"] = ["Tinapayan.Shared.Presentation"],
        ["Tinapayan.Shared.Core"] = [],
        ["Tinapayan.Shared.Postgres"] = ["Tinapayan.Shared.Core"],
        ["Tinapayan.Shared.Presentation"] = ["Tinapayan.Shared.Core"],
        ["Tinapayan.Shared.Setup"] = [],
        ["Tinapayan.Shared.Windows"] = ["Tinapayan.Shared.Components"],
        ["Tinapayan.Shared.Setup.Terminal"] = ["Tinapayan.Shared.Setup"],
        ["Tinapayan.Shared.Setup.All"] = ["Tinapayan.Shared.Setup.Terminal"],
    };

    [Test]
    public void Each_shared_project_references_only_the_shared_ones_it_may()
    {
        var problems = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Source(), "*.csproj", SearchOption.AllDirectories).Where(IsSource))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!MayReference.TryGetValue(name, out var allowed))
            {
                problems.Add($"{name} isn't in MayReference");
                continue;
            }

            problems.AddRange(XDocument.Load(file).Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
                .Where(referenced => !allowed.Contains(referenced))
                .Select(referenced => $"{name} references {referenced}"));
        }

        problems.Should().BeEmpty();
    }

    [Test]
    public void No_shared_file_names_an_app()
    {
        var naming = Directory.EnumerateFiles(Source(), "*", SearchOption.AllDirectories)
            .Where(IsSource)
            .Where(file => AppName().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(Source(), file));

        naming.Should().BeEmpty("what differs between the apps is passed in");
    }

    [GeneratedRegex("Tinapayan(RMS|BMS|SMS|MMS)", RegexOptions.IgnoreCase)]
    private static partial Regex AppName();

    private static bool IsSource(string file) =>
        !file.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj");

    private static string Source()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "Shared.slnx")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "src");
    }
}
