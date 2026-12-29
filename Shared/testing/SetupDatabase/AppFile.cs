using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AwesomeAssertions;
using Tinapayan.Shared.Setup;

namespace Tinapayan.Shared.Testing.Setup;

/// <summary>
/// An app's installer/app.psd1, which the administrator's scripts the shop's apps share (Shared/installer/scripts) read what
/// the app is from, against what its setup says it is (AppDescription): two copies, as a script can't read the setup's.
/// </summary>
public static class AppFile
{
    /// <summary>That the file beside the app's setup says what <paramref name="app"/> does, and the names the scripts make from others are the app's.</summary>
    /// <param name="testFile">The calling test's own file: the app's folder is the one its tests are in.</param>
    public static async Task ShouldSayAsync(AppDescription app, [CallerFilePath] string testFile = "")
    {
        var folder = testFile[..(testFile.Replace('\\', '/').IndexOf($"/{app.Name}/tests/", StringComparison.Ordinal) + app.Name.Length + 1)];
        var said = await ReadAsync(Path.Combine(folder, "installer", "app.psd1"));

        said.Should().Be(JsonSerializer.Serialize(new SortedDictionary<string, object?>
        {
            ["Name"] = app.Name,
            ["Role"] = app.Role,
            ["Section"] = app.Section,
            ["EarlierDatabase"] = app.EarlierDatabase,
            ["MsiUpgradeCode"] = app.MsiUpgradeCode,
            ["Api"] = app.Api is not { } api ? null : new SortedDictionary<string, object>
            {
                ["Title"] = api.Title,
                ["Service"] = api.ServiceName,
                ["Port"] = api.Port,
                ["TestPort"] = api.TestPort,
                ["Folder"] = api.Folder,
                ["SettingsFile"] = api.SettingsFile,
                ["VersionField"] = api.VersionField,
                ["Reader"] = api.ReaderRole,
                ["Switch"] = api.Switch,
            },
        }));
        app.Database.Should().Be("tinapayan", "the scripts take it for the shop's shared one");
        if (app.Api is { } service)
        {
            (service.SettingsSection, service.Exe).Should().Be((service.Folder, $"{app.Name}.{service.Folder}.exe"), "the scripts make both from the folder");
        }
    }

    // By the PowerShell every PC has, as JSON with its names in order, an API of none as null.
    private static async Task<string> ReadAsync(string path)
    {
        const string Read = """
            function Sorted($table) { $sorted = [Collections.Generic.SortedDictionary[string, object]]::new([StringComparer]::Ordinal); foreach ($key in $table.Keys) { $sorted[$key] = if ($table[$key] -is [hashtable]) { Sorted $table[$key] } else { $table[$key] } }; $sorted }
            $about = Sorted (Import-PowerShellDataFile -LiteralPath $env:APP_FILE)
            if (-not $about.ContainsKey('Api')) { $about['Api'] = $null }
            ConvertTo-Json $about -Compress -Depth 4
            """;
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", Read])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment = { ["APP_FILE"] = path },
        };

        // The one that ran the tests, when that's PowerShell 7, has its own modules first, which Windows PowerShell can't load.
        start.Environment.Remove("PSModulePath");
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        process.ExitCode.Should().Be(0, await error);
        return output.Trim();
    }
}
