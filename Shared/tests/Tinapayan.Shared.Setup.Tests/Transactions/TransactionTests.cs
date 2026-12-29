using System.Text;
using AwesomeAssertions;
using CsCheck;
using Tinapayan.Shared.Setup.Transactions;

namespace Tinapayan.Shared.Setup.Tests.Transactions;

/// <summary>
/// The install's transaction (docs/adr/0003): whatever point a failure, a cancel or a power cut comes at, the PC ends as
/// it was before the install, or, once every step is done, as the install leaves it; and setup has nothing left to finish.
/// Every point a clean install passes is tried, on real folders and files.
/// </summary>
public class TransactionTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private const string Writer = "TinapayanCafe-Setup 1.0.200 (tests)";

    /// <summary>The PC as a clean install leaves it, and every point that install passes, in order.</summary>
    private static async Task<(IReadOnlyDictionary<string, string> After, IReadOnlyList<string> Points)> CleanInstallAsync()
    {
        using var world = new InstallWorld();
        var faults = new FaultPlan();
        var outcome = await world.Runner(faults).RunAsync(world.Update(), Writer, null, Cancellation);
        outcome.Result.Should().Be(TransactionResult.Committed);
        return (world.Snapshot(), faults.Passed);
    }

    // The points after which the install is kept: its cleanup's.
    private static bool IsCommitPoint(string point) => point.StartsWith("commit", StringComparison.Ordinal);

    [Test]
    public async Task A_clean_install_puts_the_new_version_in_place_and_leaves_nothing_behind()
    {
        using var world = new InstallWorld();

        var outcome = await world.Runner().RunAsync(world.Update(), Writer, null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        outcome.Warnings.Should().BeEmpty();
        var after = world.Snapshot();
        after.Should().Contain(@"Program Files\TinapayanCafe\TinapayanCafe.Maui.exe", "new app")
            .And.Contain(@"Program Files\TinapayanCafe\installation.ini", "[Database]\nName=bakeshop\n")
            .And.Contain(@"ProgramData\TinapayanCafe\PriceApi\priceapi.json", "{\"new\":true}")
            .And.NotContainKey(@"Program Files\TinapayanCafe.new")
            .And.NotContainKey(@"Program Files\TinapayanCafe.rollback");
        world.SetupLeftNothing.Should().BeTrue();
    }

    [Test]
    public async Task A_failure_at_any_point_before_the_install_is_done_puts_the_PC_back_as_it_was()
    {
        var (_, points) = await CleanInstallAsync();

        foreach (var point in points.Where(point => !IsCommitPoint(point)))
        {
            using var world = new InstallWorld();
            var before = world.Snapshot();

            var outcome = await world.Runner(new FaultPlan().FailAt(point)).RunAsync(world.Update(), Writer, null, Cancellation);

            outcome.Result.Should().Be(TransactionResult.RolledBack, point);
            outcome.Failure.Should().BeOfType<InjectedFailureException>(point);
            world.Snapshot().Should().Equal(before, point);
            world.SetupLeftNothing.Should().BeTrue(point);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_failure_or_power_cut_armed_where_no_step_goes_puts_the_PC_back_and_says_so(bool cut)
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();
        var faults = cut ? new FaultPlan().CrashAt("database copied") : new FaultPlan().FailAt("database copied");

        var outcome = await world.Runner(faults).RunAsync(world.Update(), Writer, null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack, "a test that tested nothing mustn't leave an install it didn't mean to");
        outcome.Failure.Should().BeOfType<FaultNotReachedException>().Which.Message.Should().Contain("\"database copied\"");
        world.Snapshot().Should().Equal(before);
        world.SetupLeftNothing.Should().BeTrue();
    }

    [Test]
    public async Task A_failure_in_the_cleanup_of_a_done_install_is_a_warning_and_the_install_stays()
    {
        var (_, points) = await CleanInstallAsync();

        foreach (var point in points.Where(IsCommitPoint))
        {
            using var world = new InstallWorld();

            var outcome = await world.Runner(new FaultPlan().FailAt(point)).RunAsync(world.Update(), Writer, null, Cancellation);

            outcome.Result.Should().Be(TransactionResult.Committed, point);
            outcome.Warnings.Should().NotBeEmpty(point);
            world.Snapshot().Should().Contain(@"Program Files\TinapayanCafe\TinapayanCafe.Maui.exe", "new app");
        }
    }

    [Test]
    public async Task A_power_cut_at_any_point_is_finished_by_the_next_setup()
    {
        var (after, points) = await CleanInstallAsync();

        foreach (var point in points)
        {
            using var world = new InstallWorld();
            var before = world.Snapshot();

            var cut = () => world.Runner(new FaultPlan().CrashAt(point)).RunAsync(world.Update(), Writer, null, Cancellation);
            await cut.Should().ThrowAsync<SimulatedCrashException>(point);
            world.Runner().HasUnfinished.Should().BeTrue(point);
            var recovered = await world.Runner().RecoverAsync(null);

            var kept = IsCommitPoint(point) || point == "committed";
            recovered.Result.Should().Be(kept ? RecoveryResult.Finished : RecoveryResult.RolledBack, point);
            world.Snapshot().Should().Equal(kept ? after : before, point);
            world.SetupLeftNothing.Should().BeTrue(point);
        }
    }

    [Test]
    public async Task A_rollback_cut_short_again_and_again_is_finished_by_the_next_setup()
    {
        var (_, points) = await CleanInstallAsync();
        var failPoints = points.Where(point => !IsCommitPoint(point) && point != "committed").ToArray();

        await Gen.Select(Gen.Int[0, failPoints.Length - 1], Gen.Int[0, 30], Gen.Int[0, 30]).SampleAsync(async picked =>
        {
            var (failAt, cutAt, cutAgainAt) = picked;
            var failure = failPoints[failAt];

            // The rollback's own points, as this failure's rollback passes them.
            var rehearsal = new FaultPlan().FailAt(failure);
            using (var dry = new InstallWorld())
            {
                await dry.Runner(rehearsal).RunAsync(dry.Update(), Writer, null, Cancellation);
            }

            var rollbackPoints = rehearsal.Passed.SkipWhile(point => point != failure).Skip(1).ToArray();
            if (rollbackPoints.Length == 0)
            {
                return;
            }

            // Failed at one point and the rollback cut at another; the next setup's recovery cut too; the one after it.
            using var world = new InstallWorld();
            var before = world.Snapshot();
            var cut = rollbackPoints[cutAt % rollbackPoints.Length];
            var cutAgain = rollbackPoints[cutAgainAt % rollbackPoints.Length];
            var run = () => world.Runner(new FailThenCut(failure, cut)).RunAsync(world.Update(), Writer, null, Cancellation);
            await run.Should().ThrowAsync<SimulatedCrashException>();
            try
            {
                await world.Runner(new FaultPlan().CrashAt(cutAgain)).RecoverAsync(null);
            }
            catch (SimulatedCrashException)
            {
                // Cut again: the next one finishes it.
            }

            var recovered = await world.Runner().RecoverAsync(null);

            recovered.Result.Should().BeOneOf(RecoveryResult.RolledBack, RecoveryResult.NothingToDo);
            world.Snapshot().Should().Equal(before, $"failed at {failure}, cut at {cut}, then at {cutAgain}");
            world.SetupLeftNothing.Should().BeTrue();
        }, iter: 60, threads: 1);
    }

    [Test]
    public async Task A_version_left_aside_by_a_done_install_never_takes_the_installed_ones_place()
    {
        foreach (var crash in new[] { false, true })
        {
            foreach (var point in new[] { "step 1 begun", "swap aside", "swap in" })
            {
                using var world = new InstallWorld();
                world.LeaveVersionAside("older app");
                var before = world.Snapshot().Where(entry => !entry.Key.StartsWith(@"Program Files\TinapayanCafe.rollback", StringComparison.Ordinal));
                var faults = crash ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point);

                var run = () => world.Runner(faults).RunAsync(world.Update(), Writer, null, Cancellation);
                if (crash)
                {
                    await run.Should().ThrowAsync<SimulatedCrashException>(point);
                    await world.Runner().RecoverAsync(null);
                }
                else
                {
                    (await run()).Result.Should().Be(TransactionResult.RolledBack, point);
                }

                world.Snapshot().Should().Equal(before, $"{(crash ? "cut" : "failed")} at {point}: the installed version stays, the older one goes");
                world.SetupLeftNothing.Should().BeTrue(point);
            }
        }
    }

    [Test]
    public async Task A_rollback_whose_journal_or_rollback_folder_wont_go_ends_rolled_back_with_a_warning()
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();

        var outcome = await world.Runner(new FailingTwice(new FaultPlan().FailAt("write installation.ini"), "rolled back"))
            .RunAsync(world.Update(), Writer, null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        outcome.Warnings.Should().ContainSingle().Which.Should().Contain("couldn't be taken away");
        world.Snapshot().Should().Equal(before);
        var recovered = await world.Runner().RecoverAsync(null);
        recovered.Result.Should().Be(RecoveryResult.RolledBack, "every step was put back already: only the journal goes");
        world.Snapshot().Should().Equal(before);
        world.SetupLeftNothing.Should().BeTrue();
    }

    [Test]
    public async Task A_rollback_that_fails_keeps_the_journal_and_the_next_setup_finishes_it()
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();

        // The update fails as it writes its settings, and putting the folders back fails however often it's tried.
        var faults = new FaultPlan().FailAt("write installation.ini");
        var failing = new FailingTwice(faults, "undo 1.0");
        var outcome = await world.Runner(failing).RunAsync(world.Update(), Writer, null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RollbackIncomplete);
        outcome.RollbackFailure.Should().BeOfType<InjectedFailureException>();
        world.Runner().HasUnfinished.Should().BeTrue();
        var recovered = await world.Runner().RecoverAsync(null);
        recovered.Result.Should().Be(RecoveryResult.RolledBack);
        world.Snapshot().Should().Equal(before);
        world.SetupLeftNothing.Should().BeTrue();
    }

    [Test]
    public async Task A_cancel_mid_install_puts_the_PC_back_as_it_was()
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Cancellation);

        var outcome = await world.Runner(new CancelAt(@"stage PriceApi\appsettings.json", cancel)).RunAsync(world.Update(), Writer, null, cancel.Token);

        outcome.Result.Should().Be(TransactionResult.Cancelled);
        world.Snapshot().Should().Equal(before);
        world.SetupLeftNothing.Should().BeTrue();
    }

    [Test]
    public async Task A_damaged_setup_file_installs_nothing()
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();
        var source = new FolderSource(world.Source);
        var damaged = new DamagedSource([.. source.Files.Select((file, i) => i == 1 ? file with { Sha256 = new string('0', 64) } : file)]);

        var outcome = await world.Runner().RunAsync(world.Update(damaged), Writer, null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        outcome.Failure.Should().BeOfType<DamagedSetupException>();
        world.Snapshot().Should().Equal(before);
    }

    [Test]
    public async Task An_uninstall_cut_short_puts_TinapayanCafe_back()
    {
        using var world = new InstallWorld();
        var before = world.Snapshot();

        var cut = () => world.Runner(new FaultPlan().CrashAt("step 0 ran")).RunAsync(world.Uninstall(), Writer, null, Cancellation);
        await cut.Should().ThrowAsync<SimulatedCrashException>();
        world.Snapshot().Should().NotContainKey(@"Program Files\TinapayanCafe");
        await world.Runner().RecoverAsync(null);

        world.Snapshot().Should().Equal(before);
    }

    [Test]
    public async Task An_install_left_unfinished_must_be_finished_before_another_starts()
    {
        using var world = new InstallWorld();
        var cut = () => world.Runner(new FaultPlan().CrashAt("swap in")).RunAsync(world.Update(), Writer, null, Cancellation);
        await cut.Should().ThrowAsync<SimulatedCrashException>();

        var another = () => world.Runner().RunAsync(world.Update(), Writer, null, Cancellation);

        await another.Should().ThrowAsync<InvalidOperationException>();
    }

    [Test]
    public async Task The_steps_are_reported_as_they_run_and_as_they_are_put_back()
    {
        using var world = new InstallWorld();
        var seen = new List<TransactionProgress>();

        await world.Runner(new FaultPlan().FailAt("step 2 ran")).RunAsync(world.Update(), Writer, new Recorder(seen), Cancellation);

        seen.Where(report => report.Detail is null).Select(report => $"{report.Phase} {report.Index}").Should().Equal(
            "Running 0", "Done 0", "Running 1", "Done 1", "Running 2", "Undoing 2", "Undone 2", "Undoing 1", "Undone 1", "Undoing 0", "Undone 0");
        seen.Should().Contain(report => report.Detail == "4 of 4 files");
    }

    [Test]
    public void A_journal_line_cut_short_by_a_power_cut_is_left_out()
    {
        using var world = new InstallWorld();
        var journal = new Journal(world.JournalFile);
        journal.Append(JournalEvent.Started, writer: Writer);
        journal.Append(JournalEvent.StepBegun, 0, "Unpacking", [new DeleteFolderUndo(@"C:\x")], []);
        File.AppendAllText(world.JournalFile, "{\"format\":2,\"seq\":3,\"ev", Encoding.UTF8);

        var records = new Journal(world.JournalFile).Read();

        records.Should().HaveCount(2);
        records[1].Undo.Should().ContainSingle().Which.Should().Be(new DeleteFolderUndo(@"C:\x"));
    }

    [Test]
    public void A_record_written_after_a_line_cut_short_starts_a_line_of_its_own()
    {
        using var world = new InstallWorld();
        var journal = new Journal(world.JournalFile);
        journal.Append(JournalEvent.Started, writer: Writer);
        journal.Append(JournalEvent.StepBegun, 0, "Unpacking", [new DeleteFolderUndo(@"C:\x")], []);
        File.AppendAllText(world.JournalFile, "{\"format\":2,\"seq\":3,\"ev", Encoding.UTF8);

        // The recovery reads it, then writes as it puts the step back; the next setup reads it all again.
        var recovering = new Journal(world.JournalFile);
        recovering.Read().Should().HaveCount(2);
        recovering.Append(JournalEvent.StepUndone, 0, "Unpacking");
        recovering.Append(JournalEvent.StepUndone, 1, "Unpacking");

        new Journal(world.JournalFile).Read().Select(record => record.Event)
            .Should().Equal(JournalEvent.Started, JournalEvent.StepBegun, JournalEvent.StepUndone, JournalEvent.StepUndone);
    }

    [Test]
    [Arguments(99)]
    [Arguments(1)] // The apps' own setups' before they shared one, whose registry keys are written another way.
    public void A_journal_of_another_format_is_refused_naming_the_setup_that_wrote_it(int format)
    {
        using var world = new InstallWorld();
        Directory.CreateDirectory(world.SetupFolder);
        File.WriteAllText(world.JournalFile, $"{{\"format\":{format},\"seq\":1,\"at\":\"2026-12-10T00:00:00+08:00\",\"event\":\"Started\",\"writer\":\"TinapayanCafe-Setup 9.9.9\"}}\n");

        var another = () => new Journal(world.JournalFile).Read();

        another.Should().Throw<JournalUnreadableException>().WithMessage("*another version of setup (TinapayanCafe-Setup 9.9.9)*");
    }

    [Test]
    public void A_journal_damaged_in_the_middle_is_refused_in_words()
    {
        using var world = new InstallWorld();
        Directory.CreateDirectory(world.SetupFolder);
        File.WriteAllText(world.JournalFile, "not json\n{\"format\":2,\"seq\":2,\"at\":\"2026-12-10T00:00:00+08:00\",\"event\":\"StepDone\",\"step\":0}\n");
        var damaged = () => new Journal(world.JournalFile).Read();
        damaged.Should().Throw<JournalUnreadableException>().WithMessage("*damaged at line 1*");
    }

    /// <summary>Fails at one point, then stops dead at another, which the rollback passes.</summary>
    private sealed class FailThenCut(string failure, string cut) : IFaults
    {
        private bool failed;

        public string? NotReached => null;

        public void At(string point)
        {
            if (!failed && point == failure)
            {
                failed = true;
                throw new InjectedFailureException(point);
            }

            if (failed && point == cut)
            {
                throw new SimulatedCrashException(point);
            }
        }
    }

    /// <summary>Fails at a point every time it's reached, besides what another plan does.</summary>
    private sealed class FailingTwice(IFaults inner, string always) : IFaults
    {
        public string? NotReached => inner.NotReached;

        public void At(string point)
        {
            if (point == always)
            {
                throw new InjectedFailureException(point);
            }

            inner.At(point);
        }
    }

    /// <summary>Cancels the install as it reaches a point.</summary>
    private sealed class CancelAt(string point, CancellationTokenSource cancel) : IFaults
    {
        public string? NotReached => null;

        public void At(string reached)
        {
            if (reached == point)
            {
                cancel.Cancel();
            }
        }
    }

    private sealed class DamagedSource(IReadOnlyList<SourceFile> files) : IFileSource
    {
        public IReadOnlyList<SourceFile> Files => files;
    }

    private sealed class Recorder(List<TransactionProgress> seen) : IProgress<TransactionProgress>
    {
        public void Report(TransactionProgress value) => seen.Add(value);
    }
}
