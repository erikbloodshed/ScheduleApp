using System.Runtime.InteropServices;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Windows Installer, for the MSI an installer from before setup put on the PC (the repository's docs/adr/0003): read through msi.dll,
/// removed and put back through msiexec, with nothing to ask (/qn), and never a restart of its own (/norestart).
/// </summary>
public sealed partial class MsiInstaller(IProgramRunner programs) : IWindowsInstaller
{
    private const int InstallStateLocal = 3;

    private static string MsiExec => Path.Combine(Environment.SystemDirectory, "msiexec.exe");

    public unsafe MsiProduct? Installed(string upgradeCode)
    {
        var product = stackalloc char[39];
        if (MsiEnumRelatedProductsW(upgradeCode, 0, 0, product) != 0)
        {
            return null;
        }

        var code = new string(product);
        var installed = Features(code).Where(feature => MsiQueryFeatureStateW(code, feature) == InstallStateLocal).ToList();
        return new MsiProduct(code, Info(code, "VersionString") ?? "", Info(code, "LocalPackage"), installed);
    }

    // Every feature of the MSI's, installed or not.
    private static unsafe List<string> Features(string productCode)
    {
        var features = new List<string>();
        var feature = stackalloc char[39];
        var parent = stackalloc char[39];
        while (MsiEnumFeaturesW(productCode, (uint)features.Count, feature, parent) == 0)
        {
            features.Add(new string(feature));
        }

        return features;
    }

    public async Task UninstallAsync(string productCode, CancellationToken ct)
    {
        var result = await programs.RunAsync(MsiExec, ["/x", productCode, "/qn", "/norestart"], null, null, ct).ConfigureAwait(false);
        if (result.ExitCode is not (0 or 3010))
        {
            throw new InvalidOperationException($"Windows Installer couldn't remove the app's MSI ({productCode}): msiexec ended with {result.ExitCode}.");
        }
    }

    public async Task InstallAsync(string package, IReadOnlyList<string> features, IReadOnlyDictionary<string, string> properties, CancellationToken ct)
    {
        List<string> arguments = ["/i", package, "/qn", "/norestart", $"ADDLOCAL={string.Join(',', features)}"];
        arguments.AddRange(properties.Select(property => $"{property.Key}={property.Value}"));
        var result = await programs.RunAsync(MsiExec, arguments, null, null, ct).ConfigureAwait(false);
        if (result.ExitCode is not (0 or 3010))
        {
            throw new InvalidOperationException($"Windows Installer couldn't put back {package}: msiexec ended with {result.ExitCode}.");
        }
    }

    private static unsafe string? Info(string productCode, string property)
    {
        uint size = 0;
        var none = stackalloc char[1];
        MsiGetProductInfoW(productCode, property, none, ref size);
        var buffer = new char[size + 1];
        size++;
        fixed (char* value = buffer)
        {
            return MsiGetProductInfoW(productCode, property, value, ref size) == 0 ? new string(value, 0, (int)size) : null;
        }
    }

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint MsiEnumRelatedProductsW(string upgradeCode, uint reserved, uint productIndex, char* productBuffer);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint MsiGetProductInfoW(string product, string property, char* value, ref uint size);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial uint MsiEnumFeaturesW(string product, uint index, char* feature, char* parent);

    [LibraryImport("msi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsiQueryFeatureStateW(string product, string feature);
}
