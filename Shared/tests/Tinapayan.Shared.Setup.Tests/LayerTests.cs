using AwesomeAssertions;

namespace Tinapayan.Shared.Setup.Tests;

/// <summary>
/// Setup reaches an app only by running it (docs/adr/0003-one-setup.md): its rules and steps use no app's code, no database
/// code of theirs (EF Core, Npgsql: psql and the app's own exe do that), no UI framework, and no console UI, which is the
/// terminal project's.
/// </summary>
public class LayerTests
{
    [Test]
    public void Setups_rules_and_steps_use_nothing_but_NET()
    {
        typeof(InstallIdentity).Assembly.GetReferencedAssemblies().Select(used => used.Name!)
            .Should().OnlyContain(used => used.StartsWith("System", StringComparison.Ordinal) || used.StartsWith("Microsoft.Win32", StringComparison.Ordinal) || used == "netstandard");
    }

    [Test]
    public void Its_terminal_side_adds_the_console_UI_alone()
    {
        typeof(Terminal.SetupProgram).Assembly.GetReferencedAssemblies().Select(used => used.Name!)
            .Should().OnlyContain(used => used.StartsWith("System", StringComparison.Ordinal) || used.StartsWith("Microsoft.Win32", StringComparison.Ordinal)
                || used == "Tinapayan.Shared.Setup" || used.StartsWith("Spectre.Console", StringComparison.Ordinal));
    }
}
