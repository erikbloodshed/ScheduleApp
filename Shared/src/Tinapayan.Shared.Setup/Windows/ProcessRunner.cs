using System.Diagnostics;
using System.Text;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Runs setup's programs: no window, no console of their own (CreateNoWindow), so Ctrl+C in setup's terminal goes to
/// setup alone, which stops at its next safe point rather than leaving an installer half-done. Their output is read as
/// UTF-8, line by line.
/// </summary>
public sealed class ProcessRunner : IProgramRunner
{
    public async Task<ProgramResult> RunAsync(string program, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment,
        IProgress<string>? lines, CancellationToken ct)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using var process = new Process { StartInfo = start };
        var output = new StringBuilder();
        var errors = new StringBuilder();
        process.OutputDataReceived += (_, line) => Take(line.Data, output);
        process.ErrorDataReceived += (_, line) => Take(line.Data, errors);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Waited for to its end: a program setup started is never left running, a cancel included.
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        return new ProgramResult(process.ExitCode, output.ToString(), errors.ToString());

        void Take(string? line, StringBuilder into)
        {
            if (line is null)
            {
                return;
            }

            lock (into)
            {
                into.AppendLine(line);
            }

            if (line.Trim().Length > 0)
            {
                lines?.Report(line);
            }
        }
    }
}
