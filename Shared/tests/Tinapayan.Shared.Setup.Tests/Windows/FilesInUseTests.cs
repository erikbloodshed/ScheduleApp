using System.Diagnostics;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Tests.Windows;

/// <summary>
/// What holds files open, as Windows' Restart Manager tells it: each program by the name Windows shows for it, whole,
/// however many there are.
/// </summary>
public class FilesInUseTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayancafe-files-in-use-tests", Guid.NewGuid().ToString("N"));

    [Test]
    public async Task The_programs_holding_a_file_are_each_named_in_full()
    {
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "TinapayanCafe.Maui.dll");
        await using var held = new FileStream(file, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite);
        using var other = Process.Start(new ProcessStartInfo("powershell.exe")
        {
            ArgumentList = { "-NoProfile", "-Command", $"$f = [IO.File]::Open('{file}', 'Open', 'Read', 'ReadWrite'); 'open'; Start-Sleep 60" },
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true,
        })!;
        try
        {
            (await other.StandardOutput.ReadLineAsync(TestContext.Current!.Execution.CancellationToken)).Should().Be("open");

            FilesInUse.WhoHolds([file]).Should().BeEquivalentTo(Name(Process.GetCurrentProcess()), Name(other));
        }
        finally
        {
            other.Kill();
        }
    }

    [Test]
    public void A_file_no_one_holds_has_no_one_named()
    {
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "free.txt");
        File.WriteAllText(file, "free");

        FilesInUse.WhoHolds([file]).Should().BeEmpty();
    }

    // The name Windows shows for a program: its description, as Task Manager does, or else its file's name.
    private static string Name(Process process)
    {
        var description = process.MainModule!.FileVersionInfo.FileDescription;
        return string.IsNullOrWhiteSpace(description) ? process.MainModule.ModuleName : description;
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }
}
