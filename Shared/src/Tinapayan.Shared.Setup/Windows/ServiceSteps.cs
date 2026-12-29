using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Windows;

/// <summary>The app's API's service made, or set as it should be; undone by putting back the one there was, or removing it.</summary>
public sealed class ServiceStep(ServiceConfig config, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new RestoreServiceUndo(config.Name, context.Windows.Services.Query(config.Name))));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var services = context.Windows.Services;
        if (services.Query(config.Name) is null)
        {
            services.Create(config);
        }
        else
        {
            services.Configure(config);
        }

        return Task.CompletedTask;
    }
}

/// <summary>A service taken away (stopped first); undone by making it again as it was.</summary>
public sealed class RemoveServiceStep(string name, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(context.Windows.Services.Query(name) is { } before ? StepChanges.UndoneBy(new RestoreServiceUndo(name, before)) : StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        await context.Windows.Services.StopAsync(name, ct).ConfigureAwait(false);
        context.Windows.Services.Delete(name);
    }
}

/// <summary>A service put back as it was set, or taken away (stopped first) where there was none.</summary>
public sealed record RestoreServiceUndo(string Name, ServiceConfig? Before) : UndoAction
{
    public override string Describe() => Before is null ? $"Took away the service {Name}" : $"Put the service {Name} back as it was";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        var services = context.Windows.Services;
        if (Before is null)
        {
            if (services.Query(Name) is not null)
            {
                await services.StopAsync(Name, ct).ConfigureAwait(false);
                services.Delete(Name);
            }
        }
        else if (services.Query(Name) is null)
        {
            services.Create(Before);
        }
        else
        {
            services.Configure(Before);
        }
    }
}

/// <summary>A service stopped (the app's API, before its files and database change); undone by starting it again if it ran.</summary>
public sealed class StopServiceStep(string name, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new ServiceRunningUndo(name, context.Windows.Services.State(name) == ServiceState.Running)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => context.Windows.Services.StopAsync(name, ct);
}

/// <summary>A service started; undone by stopping it. One that doesn't start is said with why, from its log in <paramref name="dataFolder"/>.</summary>
public sealed class StartServiceStep(string name, string dataFolder, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new ServiceRunningUndo(name, context.Windows.Services.State(name) == ServiceState.Running)));

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        context.ServiceStarts();
        try
        {
            await context.Windows.Services.StartAsync(name, ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            throw new InvalidOperationException(ServiceLog.Explain(failure.Message, dataFolder, context), failure);
        }

        context.Faults.At("service started");
    }
}

/// <summary>A service left running, or stopped, as it was.</summary>
public sealed record ServiceRunningUndo(string Name, bool WasRunning) : UndoAction
{
    public override string Describe() => WasRunning ? $"Started the service {Name} again" : $"Stopped the service {Name}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        var services = context.Windows.Services;
        var state = services.State(Name);
        if (WasRunning && state is ServiceState.Stopped)
        {
            await services.StartAsync(Name, ct).ConfigureAwait(false);
        }
        else if (!WasRunning && state is ServiceState.Running or ServiceState.Changing)
        {
            await services.StopAsync(Name, ct).ConfigureAwait(false);
        }
    }
}

/// <summary>Firewall rules made where they're missing; undone by removing the ones it made. Ones there already are kept as they are.</summary>
public sealed class FirewallRulesStep(IReadOnlyList<FirewallRule> rules, string title) : ITransactionStep
{
    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var undo = new List<UndoAction>();
        foreach (var rule in rules)
        {
            if (!await context.Windows.Firewall.ExistsAsync(rule.Name, ct).ConfigureAwait(false))
            {
                undo.Add(new RemoveFirewallRuleUndo(rule.Name));
            }
        }

        return new StepChanges(undo, []);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        foreach (var rule in rules)
        {
            if (!await context.Windows.Firewall.ExistsAsync(rule.Name, ct).ConfigureAwait(false))
            {
                await context.Windows.Firewall.AddAsync(rule, ct).ConfigureAwait(false);
            }
        }
    }
}

/// <summary>Firewall rules removed; undone by making again the ones that were there.</summary>
public sealed class RemoveFirewallRulesStep(IReadOnlyList<FirewallRule> rules, string title) : ITransactionStep
{
    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var undo = new List<UndoAction>();
        foreach (var rule in rules)
        {
            if (await context.Windows.Firewall.ExistsAsync(rule.Name, ct).ConfigureAwait(false))
            {
                undo.Add(new AddFirewallRuleUndo(rule));
            }
        }

        return new StepChanges(undo, []);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        foreach (var rule in rules)
        {
            await context.Windows.Firewall.RemoveAsync(rule.Name, ct).ConfigureAwait(false);
        }
    }
}

public sealed record RemoveFirewallRuleUndo(string Name) : UndoAction
{
    public override string Describe() => $"Removed the firewall rule \"{Name}\"";

    public override Task UndoAsync(TransactionContext context, CancellationToken ct) => context.Windows.Firewall.RemoveAsync(Name, ct);
}

public sealed record AddFirewallRuleUndo(FirewallRule Rule) : UndoAction
{
    public override string Describe() => $"Made the firewall rule \"{Rule.Name}\" again";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!await context.Windows.Firewall.ExistsAsync(Rule.Name, ct).ConfigureAwait(false))
        {
            await context.Windows.Firewall.AddAsync(Rule, ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The MSI an installer from before setup put here removed, once, setup's install taking its place (the repository's docs/adr/0003).
/// Windows' own copy of it is copied first, with its features and the database's name it had: undone by installing that
/// copy again as it was.
/// </summary>
/// <param name="properties">The MSI's properties to put it back with: DATABASENAME, and DATABASESERVER where the database is another PC's.</param>
public sealed class RemoveMsiStep(string upgradeCode, IReadOnlyDictionary<string, string> properties, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        if (context.Windows.Installer.Installed(upgradeCode) is not { } product)
        {
            return Task.FromResult(StepChanges.None);
        }

        if (product.CachedPackage is not { } cached || !File.Exists(cached))
        {
            throw new InvalidOperationException(
                $"Windows' copy of version {product.Version}'s MSI is gone, so setup couldn't put it back if anything failed. Uninstall it from Settings > Apps first, then run setup again.");
        }

        var copy = context.NewCopyPath("app.msi");
        File.Copy(cached, copy);
        return Task.FromResult(StepChanges.UndoneBy(new ReinstallMsiUndo(upgradeCode, copy, product.Features, properties)));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        if (context.Windows.Installer.Installed(upgradeCode) is { } product)
        {
            await context.Windows.Installer.UninstallAsync(product.ProductCode, ct).ConfigureAwait(false);
        }
    }
}

/// <summary>The MSI put back from the copy of it, with the features and properties it had.</summary>
public sealed record ReinstallMsiUndo(string UpgradeCode, string Package, IReadOnlyList<string> Features, IReadOnlyDictionary<string, string> Properties) : UndoAction
{
    public override string Describe() => "Put the app back as its MSI installed it";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (context.Windows.Installer.Installed(UpgradeCode) is null)
        {
            await context.Windows.Installer.InstallAsync(Package, Features, Properties, ct).ConfigureAwait(false);
        }
    }
}
