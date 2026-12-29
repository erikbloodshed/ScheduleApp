namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>
/// A step of the install's transaction (the repository's docs/adr/0003). Before it changes anything it says how to put back what it will
/// change, and what to drop once the install is done (<see cref="CaptureAsync"/>, which reads but doesn't change the PC,
/// beyond copies in the rollback folder and what a done install's failed cleanup left, which nothing undoes); the journal
/// keeps that; then it runs.
/// </summary>
public interface ITransactionStep
{
    /// <summary>What it does, in words: "Putting the app 1.0.142 in place".</summary>
    string Title { get; }

    Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct);

    /// <summary>Does it, reporting what it's at in <paramref name="detail"/> ("812 of 1,920 files").</summary>
    Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct);
}

/// <summary>What a step will change: how each is put back, in the order they're changed, and what's dropped once done.</summary>
public sealed record StepChanges(IReadOnlyList<UndoAction> Undo, IReadOnlyList<CommitAction> Commit)
{
    public static StepChanges None { get; } = new([], []);

    public static StepChanges UndoneBy(params UndoAction[] undo) => new(undo, []);
}
