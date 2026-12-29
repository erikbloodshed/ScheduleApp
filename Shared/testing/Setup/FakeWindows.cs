using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Testing.Setup;

/// <summary>
/// Windows services, the firewall and Windows Installer as setup's tests have them (an exception to tests having no fakes,
/// for setup): each needs an administrator, and each would leave the PC changed. They keep what's set, and say it whole, so a
/// test can compare it before and after a rollback. Programs run for real.
/// </summary>
internal sealed class FakeWindows
{
    public FakeServices Services { get; } = new();

    public FakeFirewall Firewall { get; } = new();

    public FakeInstaller Installer { get; } = new();

    public WindowsPorts Ports => new(Services, Firewall, Installer, new ProcessRunner());

    /// <summary>Everything set, in one line each, sorted.</summary>
    public string State => string.Join("\n", [.. Services.Described, .. Firewall.Described, .. Installer.Described]);
}

internal sealed class FakeServices : IServiceManager
{
    private readonly Dictionary<string, (ServiceConfig Config, ServiceState State)> services = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> Described => services.OrderBy(service => service.Key, StringComparer.Ordinal)
        .Select(service => $"service {service.Value.Config} {service.Value.State}");

    /// <summary>What a service does as it's started, where it doesn't start.</summary>
    public Action<string>? FailsToStart { get; set; }

    public void Add(ServiceConfig config, ServiceState state) => services[config.Name] = (config, state);

    public ServiceConfig? Query(string name) => services.TryGetValue(name, out var service) ? service.Config : null;

    public ServiceState State(string name) => services.TryGetValue(name, out var service) ? service.State : ServiceState.Missing;

    public void Create(ServiceConfig config)
    {
        if (services.ContainsKey(config.Name))
        {
            throw new InvalidOperationException($"The service {config.Name} is there already.");
        }

        services[config.Name] = (config, ServiceState.Stopped);
    }

    public void Configure(ServiceConfig config) => services[config.Name] = (config, State(config.Name));

    public void Delete(string name)
    {
        if (State(name) == ServiceState.Running)
        {
            throw new InvalidOperationException($"The service {name} is running: it's stopped before it's removed.");
        }

        services.Remove(name);
    }

    public Task StartAsync(string name, CancellationToken ct)
    {
        FailsToStart?.Invoke(name);
        services[name] = (Query(name) ?? throw new InvalidOperationException($"There's no service {name}."), ServiceState.Running);
        return Task.CompletedTask;
    }

    public Task StopAsync(string name, CancellationToken ct)
    {
        if (Query(name) is { } config)
        {
            services[name] = (config, ServiceState.Stopped);
        }

        return Task.CompletedTask;
    }
}

internal sealed class FakeFirewall : IFirewall
{
    private readonly Dictionary<string, FirewallRule> rules = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> Described => rules.OrderBy(rule => rule.Key, StringComparer.Ordinal).Select(rule => $"rule {rule.Value}");

    public Task<bool> ExistsAsync(string name, CancellationToken ct) => Task.FromResult(rules.ContainsKey(name));

    public Task AddAsync(FirewallRule rule, CancellationToken ct)
    {
        rules[rule.Name] = rule;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string name, CancellationToken ct)
    {
        rules.Remove(name);
        return Task.CompletedTask;
    }
}

internal sealed class FakeInstaller : IWindowsInstaller
{
    public MsiProduct? Product { get; set; }

    /// <summary>The package last installed, with its features and properties.</summary>
    public string? Reinstalled { get; private set; }

    public IEnumerable<string> Described => Product is null ? [] : [$"msi {Product.ProductCode} {Product.Version} [{string.Join(",", Product.Features)}]"];

    public MsiProduct? Installed(string upgradeCode) => Product;

    public Task UninstallAsync(string productCode, CancellationToken ct)
    {
        Product = null;
        return Task.CompletedTask;
    }

    public Task InstallAsync(string package, IReadOnlyList<string> features, IReadOnlyDictionary<string, string> properties, CancellationToken ct)
    {
        if (!File.Exists(package))
        {
            throw new FileNotFoundException("The package to put back isn't there.", package);
        }

        Reinstalled = $"{File.ReadAllText(package)} [{string.Join(",", features)}] {string.Join(" ", properties.Select(p => $"{p.Key}={p.Value}"))}";
        Product = new MsiProduct("{6B88DB2A-D877-4F5E-86BE-23616934330F}", File.ReadAllText(package), package, features);
        return Task.CompletedTask;
    }
}
