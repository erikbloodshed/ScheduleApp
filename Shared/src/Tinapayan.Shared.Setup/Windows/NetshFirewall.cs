using System.Globalization;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>
/// Windows Firewall's rules through netsh, matched by their names: what netsh says is in the PC's language, so only its
/// exit code is read. A rule is made in, on its port, from the local subnet, on private networks, as the MSI made them.
/// </summary>
public sealed class NetshFirewall(IProgramRunner programs) : IFirewall
{
    private static string Netsh => Path.Combine(Environment.SystemDirectory, "netsh.exe");

    public async Task<bool> ExistsAsync(string name, CancellationToken ct) =>
        (await programs.RunAsync(Netsh, ["advfirewall", "firewall", "show", "rule", $"name={name}"], null, null, ct).ConfigureAwait(false)).ExitCode == 0;

    public async Task AddAsync(FirewallRule rule, CancellationToken ct)
    {
        var result = await programs.RunAsync(Netsh,
            ["advfirewall", "firewall", "add", "rule", $"name={rule.Name}", "dir=in", "action=allow", $"protocol={rule.Protocol}",
                $"localport={rule.Port.ToString(CultureInfo.InvariantCulture)}", "remoteip=localsubnet", "profile=private", $"description={rule.Description}"],
            null, null, ct).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Windows Firewall didn't take the rule \"{rule.Name}\": {result.Said}");
        }
    }

    public async Task RemoveAsync(string name, CancellationToken ct)
    {
        if (await ExistsAsync(name, ct).ConfigureAwait(false))
        {
            var result = await programs.RunAsync(Netsh, ["advfirewall", "firewall", "delete", "rule", $"name={name}"], null, null, ct).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException($"Windows Firewall didn't remove the rule \"{name}\": {result.Said}");
            }
        }
    }
}
