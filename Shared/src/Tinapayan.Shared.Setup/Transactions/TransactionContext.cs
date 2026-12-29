using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>
/// What a transaction's steps, undos and commits work with (the repository's docs/adr/0003): the rollback folder, where copies of what's
/// changed are kept until the install is done; the faults a test sets off; and how long to wait between tries of what
/// another program may hold for a moment (an antivirus reading a file).
/// </summary>
public sealed class TransactionContext(string rollbackFolder, IFaults? faults = null)
{
    /// <summary>The waits between the tries of an operation another program may hold up: none in tests.</summary>
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
        [TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)];

    /// <summary>Where copies of what's changed are kept, for its administrators alone, until the install is done.</summary>
    public string RollbackFolder { get; } = rollbackFolder;

    /// <summary>
    /// When the app's service was started (<see cref="ServiceStarts"/>), or setup began where it hasn't been yet. What's logged
    /// before that is the earlier service's, which ran on while setup asked and downloaded: it doesn't say why this one failed.
    /// </summary>
    public DateTimeOffset ServiceStartedAt { get; private set; } = DateTimeOffset.Now;

    /// <summary>The app's service is about to be started.</summary>
    public void ServiceStarts() => ServiceStartedAt = DateTimeOffset.Now;

    public IFaults Faults { get; } = faults ?? NoFaults.Instance;

    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = DefaultRetryDelays;

    /// <summary>
    /// What setup changes that needs an administrator: the service, the firewall, Windows Installer, programs it runs. The
    /// real ones in setup; fakes in tests, which can't make services. Without any, a step needing them refuses.
    /// </summary>
    public WindowsPorts Windows
    {
        get => windows ?? throw new InvalidOperationException("This setup was given no Windows ports: it can't change services, the firewall or Windows Installer.");
        init => windows = value;
    }

    private readonly WindowsPorts? windows;

    /// <summary>A new path in the rollback folder for a step's copy of something, named after it.</summary>
    public string NewCopyPath(string name)
    {
        Directory.CreateDirectory(RollbackFolder);
        return Path.Combine(RollbackFolder, $"{Guid.NewGuid():N}-{name}");
    }
}

/// <summary>
/// Where a test makes setup fail or stop dead (the repository's docs/adr/0003): the transaction and its steps call <see cref="At"/> at each
/// point a failure or a power cut could come. Setup itself has none; a test copy of the install can be given one
/// (--fail-after), to try its rollback for real.
/// </summary>
public interface IFaults
{
    void At(string point);

    /// <summary>
    /// The point armed for the steps that none of them reached, or null: an install isn't kept with one, as the test it
    /// was armed for (--fail-after) tested nothing, and its run would otherwise go on as if it had.
    /// </summary>
    string? NotReached { get; }
}

/// <summary>No faults: setup as it runs on the shop's PCs.</summary>
public sealed class NoFaults : IFaults
{
    public static readonly NoFaults Instance = new();

    public string? NotReached => null;

    public void At(string point)
    {
    }
}

/// <summary>A failure a test set off: setup rolls back, as it would after any failure.</summary>
public sealed class InjectedFailureException(string point) : Exception($"Setup was made to fail at \"{point}\", as a test.")
{
    public string Point { get; } = point;
}

/// <summary>A test's point that the steps never reached: setup rolls back, the test having tested nothing.</summary>
public sealed class FaultNotReachedException(string point)
    : Exception($"Setup was made to fail at \"{point}\", which this run never reaches, so it tested nothing: it was put back.")
{
    public string Point { get; } = point;
}

/// <summary>
/// A power cut a test set off: setup stops dead, as if its process had been ended, leaving its journal for the next run.
/// Nothing in setup catches it.
/// </summary>
public sealed class SimulatedCrashException(string point) : Exception($"Setup was made to stop dead at \"{point}\", as a test.")
{
    public string Point { get; } = point;
}

/// <summary>
/// The faults a test arms: each point setup passes is recorded; the one armed fails (or stops setup dead) the given number
/// of times it's reached, and then lets setup by.
/// </summary>
public sealed class FaultPlan : IFaults
{
    private readonly List<string> passed = [];
    private string? armed;
    private bool crash;
    private int timesLeft;

    /// <summary>Every point passed, in order.</summary>
    public IReadOnlyList<string> Passed => passed;

    public FaultPlan FailAt(string point, int times = 1) => Arm(point, crash: false, times);

    public FaultPlan CrashAt(string point) => Arm(point, crash: true, times: 1);

    // The points passed after the steps (the commit, a rollback) are never NotReached: the run hasn't got to them yet.
    public string? NotReached =>
        armed is { } point && !passed.Contains(point)
        && !point.StartsWith("commit ", StringComparison.Ordinal) && !point.StartsWith("undo ", StringComparison.Ordinal)
        && point is not ("committed" or "rolled back")
            ? point
            : null;

    private FaultPlan Arm(string point, bool crash, int times)
    {
        armed = point;
        this.crash = crash;
        timesLeft = times;
        return this;
    }

    public void At(string point)
    {
        passed.Add(point);
        if (timesLeft > 0 && string.Equals(point, armed, StringComparison.Ordinal))
        {
            timesLeft--;
            throw crash ? new SimulatedCrashException(point) : new InjectedFailureException(point);
        }
    }
}
