namespace Tinapayan.Shared.Setup.Transactions;

/// <summary>How an install's transaction ended.</summary>
public enum TransactionResult
{
    /// <summary>Every step done and kept.</summary>
    Committed,

    /// <summary>A step failed, and everything was put back as it was.</summary>
    RolledBack,

    /// <summary>Cancelled, and everything put back as it was.</summary>
    Cancelled,

    /// <summary>A step failed, and putting it back failed too: the journal stays for the next setup to finish.</summary>
    RollbackIncomplete,
}

/// <summary>Where a step is, for the screen.</summary>
public enum StepPhase
{
    Running,
    Done,
    Undoing,
    Undone,
}

public sealed record TransactionProgress(StepPhase Phase, int Index, int Count, string Title, string? Detail = null);

/// <summary>How the transaction ended, and why: the step that failed, and what failed in putting it back.</summary>
public sealed record TransactionOutcome(
    TransactionResult Result,
    Exception? Failure = null,
    string? FailedStep = null,
    Exception? RollbackFailure = null,
    IReadOnlyList<string>? Warnings = null)
{
    public IReadOnlyList<string> Warnings { get; init; } = Warnings ?? [];
}

/// <summary>What a setup found left by one before it, and did about it.</summary>
public enum RecoveryResult
{
    /// <summary>There was nothing unfinished.</summary>
    NothingToDo,

    /// <summary>An install stopped part-way was put back as it was before it.</summary>
    RolledBack,

    /// <summary>An install done, but not cleaned up, was cleaned up.</summary>
    Finished,

    /// <summary>Putting it back failed again: the journal stays.</summary>
    RollbackIncomplete,
}

/// <summary>
/// Runs an install's steps as one transaction (the repository's docs/adr/0003): each step's way back written to the journal before it
/// changes anything; on a failure or a cancel, every step begun put back, last first; once all are done, the transaction
/// committed and its leftovers dropped. A setup that finds a journal (a power cut, a closed window) finishes it with
/// <see cref="RecoverAsync"/>: putting back an install stopped part-way, or cleaning up one that was done. The rollback
/// after a failure reads the journal too, so it's the same either way.
/// </summary>
public sealed class TransactionRunner(TransactionContext context, string journalFile)
{
    private readonly Journal journal = new(journalFile);

    /// <summary>A setup before this one left its install unfinished: it's to be recovered before anything else.</summary>
    public bool HasUnfinished => journal.Exists;

    /// <param name="writer">This setup's version and the path of its copy of itself, which can recover the journal.</param>
    public async Task<TransactionOutcome> RunAsync(IReadOnlyList<ITransactionStep> steps, string writer,
        IProgress<TransactionProgress>? progress, CancellationToken ct)
    {
        if (journal.Exists)
        {
            throw new InvalidOperationException("A setup's install is unfinished: recover it first.");
        }

        journal.Append(JournalEvent.Started, writer: writer);
        string? current = null;
        try
        {
            for (var i = 0; i < steps.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var step = steps[i];
                current = step.Title;
                context.Faults.At($"step {i} capture");
                var changes = await step.CaptureAsync(context, ct).ConfigureAwait(false);
                journal.Append(JournalEvent.StepBegun, i, step.Title, changes.Undo, changes.Commit);
                context.Faults.At($"step {i} begun");
                progress?.Report(new TransactionProgress(StepPhase.Running, i, steps.Count, step.Title));
                var index = i;
                var detail = progress is null ? null : new InlineProgress<string>(text => progress.Report(new TransactionProgress(StepPhase.Running, index, steps.Count, step.Title, text)));
                await step.RunAsync(context, detail, ct).ConfigureAwait(false);
                context.Faults.At($"step {i} ran");
                journal.Append(JournalEvent.StepDone, i, step.Title);
                progress?.Report(new TransactionProgress(StepPhase.Done, i, steps.Count, step.Title));
            }

            if (context.Faults.NotReached is { } unreached)
            {
                current = null;
                throw new FaultNotReachedException(unreached);
            }
        }
        catch (Exception failure) when (failure is not SimulatedCrashException)
        {
            var cancelled = failure is OperationCanceledException && ct.IsCancellationRequested;
            var (rollback, leftBehind) = await RollBackAsync(progress).ConfigureAwait(false);
            return rollback is null
                ? new TransactionOutcome(cancelled ? TransactionResult.Cancelled : TransactionResult.RolledBack, failure, current, Warnings: leftBehind)
                : new TransactionOutcome(TransactionResult.RollbackIncomplete, failure, current, rollback);
        }

        var warnings = await CommitAsync().ConfigureAwait(false);
        return new TransactionOutcome(TransactionResult.Committed, Warnings: warnings);
    }

    /// <summary>Finishes what a setup before this one left: rolled back, or cleaned up if it was done.</summary>
    public async Task<(RecoveryResult Result, Exception? Failure, IReadOnlyList<string> Warnings)> RecoverAsync(IProgress<TransactionProgress>? progress)
    {
        var records = journal.Read();
        if (records.Count == 0)
        {
            journal.Delete();
            return (RecoveryResult.NothingToDo, null, []);
        }

        if (records.Any(record => record.Event == JournalEvent.Committing))
        {
            return (RecoveryResult.Finished, null, await FinishCommitAsync(records).ConfigureAwait(false));
        }

        var (failure, warnings) = await RollBackAsync(progress).ConfigureAwait(false);
        return (failure is null ? RecoveryResult.RolledBack : RecoveryResult.RollbackIncomplete, failure, warnings);
    }

    // Every step begun and not yet put back, last first, each one's changes last first; the journal dropped once all are.
    // A failure that outlasts its tries stops it, with the journal left saying which steps are still to put back. Once
    // every step is put back, the PC is as it was: a journal or rollback folder that won't go is only a warning.
    private async Task<(Exception? Failure, IReadOnlyList<string> Warnings)> RollBackAsync(IProgress<TransactionProgress>? progress)
    {
        var records = journal.Read();
        var begun = records.Where(record => record.Event == JournalEvent.StepBegun).ToList();
        var undone = records.Where(record => record.Event == JournalEvent.StepUndone).Select(record => record.Step).ToHashSet();
        var count = begun.Count == 0 ? 0 : begun.Max(record => record.Step!.Value) + 1;
        foreach (var step in begun.OrderByDescending(record => record.Step))
        {
            var index = step.Step!.Value;
            if (undone.Contains(index))
            {
                continue;
            }

            var title = step.Title ?? $"Step {index + 1}";
            progress?.Report(new TransactionProgress(StepPhase.Undoing, index, count, title));
            var actions = step.Undo ?? [];
            for (var k = actions.Count - 1; k >= 0; k--)
            {
                var action = actions[k];
                try
                {
                    context.Faults.At($"undo {index}.{k}");
                    await RetryAsync(() => action.UndoAsync(context, CancellationToken.None)).ConfigureAwait(false);
                }
                catch (Exception failure) when (failure is not SimulatedCrashException)
                {
                    return (failure, []);
                }
            }

            journal.Append(JournalEvent.StepUndone, index, title);
            progress?.Report(new TransactionProgress(StepPhase.Undone, index, count, title));
        }

        try
        {
            context.Faults.At("rolled back");
            journal.Delete();
            FileOperations.DeleteFolder(context.RollbackFolder);
            return (null, []);
        }
        catch (Exception failure) when (failure is not SimulatedCrashException)
        {
            // Every step is put back: a journal left says so, and the next setup only takes it away.
            return (null, [$"Setup's journal or rollback folder ({context.RollbackFolder}) couldn't be taken away: {failure.Message}"]);
        }
    }

    private async Task<IReadOnlyList<string>> CommitAsync()
    {
        journal.Append(JournalEvent.Committing);
        return await FinishCommitAsync(journal.Read()).ConfigureAwait(false);
    }

    // The install is kept: what each step said to drop once it's done is dropped, a failure only a warning.
    private async Task<IReadOnlyList<string>> FinishCommitAsync(IReadOnlyList<JournalRecord> records)
    {
        var warnings = new List<string>();
        var actions = records.Where(record => record.Event == JournalEvent.StepBegun).SelectMany(record => record.Commit ?? []).ToList();
        for (var n = 0; n < actions.Count; n++)
        {
            var action = actions[n];
            try
            {
                context.Faults.At($"commit {n}");
                await RetryAsync(() => action.CommitAsync(context, CancellationToken.None)).ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is not SimulatedCrashException)
            {
                warnings.Add($"{action.Describe()} failed: {failure.Message}");
            }
        }

        try
        {
            context.Faults.At("committed");
            journal.Delete();
            FileOperations.DeleteFolder(context.RollbackFolder);
        }
        catch (Exception failure) when (failure is not SimulatedCrashException)
        {
            // The install is kept whatever fails here: the next setup finds the journal and finishes the cleanup.
            warnings.Add($"Setup's journal or rollback folder ({context.RollbackFolder}) couldn't be taken away: {failure.Message}");
        }

        return warnings;
    }

    // Tried again while another program holds what it needs for a moment; a test's failure is tried again too, so a test
    // decides how many times it fails.
    private async Task RetryAsync(Func<Task> action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await action().ConfigureAwait(false);
                return;
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException or InjectedFailureException
                                         && attempt < context.RetryDelays.Count)
            {
                await Task.Delay(context.RetryDelays[attempt]).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A progress that reports where it's told, at once, on the thread it's on.</summary>
    private sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
