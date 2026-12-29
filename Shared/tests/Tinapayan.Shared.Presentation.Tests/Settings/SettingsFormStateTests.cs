using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Settings;

namespace Tinapayan.Shared.Presentation.Tests.Settings;

/// <summary>A settings page's fields (SettingsFormState): what counts as changed, and what Save, Discard and another load do with it.</summary>
public class SettingsFormStateTests
{
    [Test]
    public async Task Save_and_Discard_can_run_only_while_the_fields_differ_from_whats_saved()
    {
        var form = new Form();
        form.Rate = 3m;
        (form.HasUnsavedChanges, form.SaveCommand.CanExecute()).Should().Be((false, false), "nothing can be saved over what hasn't been read");

        await form.LoadCommand.ExecuteAsync();
        (form.Rate, form.HasUnsavedChanges).Should().Be((12m, false));

        form.Rate = 15m;
        (form.SaveCommand.CanExecute(), form.DiscardCommand.CanExecute()).Should().Be((true, true));

        form.Rate = 12m;
        form.SaveCommand.CanExecute().Should().BeFalse("typed back as it was, there's nothing to save");
    }

    [Test]
    public async Task Discard_puts_back_whats_saved_and_Save_makes_whats_typed_it()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.Rate = 15m;

        await form.DiscardCommand.ExecuteAsync();
        (form.Rate, form.HasUnsavedChanges).Should().Be((12m, false));

        form.Rate = 20m;
        await form.SaveCommand.ExecuteAsync();
        (form.Saved, form.HasUnsavedChanges).Should().Be((20m, false));
    }

    [Test]
    public async Task A_refused_save_keeps_whats_typed_unsaved()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.Rate = -1m;

        await form.SaveCommand.ExecuteAsync();

        (form.Saved, form.Rate, form.HasUnsavedChanges, form.ErrorMessage).Should().Be((12m, -1m, true, "A rate can't be negative."));
    }

    [Test]
    public async Task Whats_typed_while_a_save_runs_stays_unsaved()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.Rate = 15m;
        form.Writing = new TaskCompletionSource();

        var saving = form.SaveCommand.ExecuteAsync();
        form.Rate = 16m;
        form.Writing.SetResult();
        await saving;

        (form.Saved, form.Rate, form.HasUnsavedChanges).Should().Be((15m, 16m, true));
        form.Rate = 15m;
        form.HasUnsavedChanges.Should().BeFalse();
    }

    // The page has been left by then: what was given up mustn't be there to save as it's opened again.
    [Test]
    public async Task Discarding_when_whats_saved_cant_be_read_still_gives_the_changes_up()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.Rate = 15m;
        form.IsOut = true;

        await form.DiscardCommand.ExecuteAsync();
        form.ErrorMessage.Should().NotBeNull();
        (form.HasUnsavedChanges, form.SaveCommand.CanExecute()).Should().Be((false, false));

        form.IsOut = false;
        await form.LoadCommand.ExecuteAsync();
        form.Rate.Should().Be(12m);
    }

    // Another PC's change has the page showing load again.
    [Test]
    public async Task Loading_again_shows_another_PCs_change_but_never_over_whats_being_typed()
    {
        var form = new Form();
        await form.LoadCommand.ExecuteAsync();
        form.Saved = 13m;
        await form.LoadCommand.ExecuteAsync();
        form.Rate.Should().Be(13m);

        form.Rate = 15m;
        form.Saved = 14m;
        await form.LoadCommand.ExecuteAsync();

        form.Rate.Should().Be(15m);
        await form.DiscardCommand.ExecuteAsync();
        form.Rate.Should().Be(14m, "Discard shows what's saved now");
    }

    private sealed class Form() : SettingsFormState(new LoggerConfiguration().CreateLogger())
    {
        private decimal _rate;

        public decimal Saved { get; set; } = 12m;

        public decimal Rate
        {
            get => _rate;
            set => RaiseAndSetIfChanged(ref _rate, value);
        }

        protected override object Fields => Rate;

        public TaskCompletionSource? Writing { get; set; }

        public bool IsOut { get; set; }

        protected override Task ReadAsync()
        {
            if (IsOut)
            {
                throw new BusinessRuleException("The database can't be reached.");
            }

            Rate = Saved;
            return Task.CompletedTask;
        }

        protected override async Task WriteAsync()
        {
            Saved = Rate >= 0m ? Rate : throw new BusinessRuleException("A rate can't be negative.");
            await (Writing?.Task ?? Task.CompletedTask);
        }
    }
}
