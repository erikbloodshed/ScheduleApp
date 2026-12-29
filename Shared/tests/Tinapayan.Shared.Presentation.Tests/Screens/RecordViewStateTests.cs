using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using ILogger = Serilog.ILogger;

namespace Tinapayan.Shared.Presentation.Tests.Screens;

/// <summary>A record view that shows a new record while nothing is open in it (RecordViewState.StartBlank, docs/adr/0017), and one that doesn't.</summary>
public class RecordViewStateTests
{
    private static readonly ILogger Log = new LoggerConfiguration().CreateLogger();

    private sealed class Note : ScreenState, ITabForm, IDisposable
    {
        public Note()
            : base(Log)
        {
        }

        public int RecordId { get; set => RaiseAndSetIfChanged(ref field, value); }

        public string TabTitle => $"Note {RecordId}";

        public bool HasUnsavedChanges { get; set => RaiseAndSetIfChanged(ref field, value); }

        public int Starts { get; private set; }

        public bool IsDisposed { get; private set; }

        public void StartNew()
        {
            RecordId = 0;
            Starts++;
        }

        /// <summary>Whether what's typed may go; asked, it's thrown away.</summary>
        public bool MayGo { get; set; } = true;

        public Task<bool> ResolveUnsavedChangesAsync(bool revert)
        {
            HasUnsavedChanges &= !MayGo;
            return Task.FromResult(MayGo);
        }

        public void FollowOwnSaveOf(IEnumerable<int> ids)
        {
        }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class Notes : RecordViewState<Note, object>
    {
        private readonly bool _showsBlank;

        public Notes(bool showsBlank = true)
            : base(Log)
        {
            _showsBlank = showsBlank;
            OpenBlank();
        }

        protected override Action<Note>? StartBlank => _showsBlank ? static note => note.StartNew() : null;

        public override ScreenCommand LoadCommand { get; } = ScreenCommand.Of(() => { });

        public override ScreenCommand NewCommand { get; } = ScreenCommand.Of(() => { });

        protected override Note NewForm() => new();

        public override bool OpenByName(string text) => false;

        public override void OpenRecord(int id) => OpenInTab(id, keep: false, note => note.RecordId = id);

        public void OpenKept(int id) => OpenInTab(id, keep: true, note => note.RecordId = id);

        public Task StartNewAsync() => AfterUnsavedChangesAsync(() => OpenDraft(static note => note.StartNew()));

        public Task DeleteAsync(int id)
        {
            ConfirmDelete.RegisterHandler(question => question.SetOutput(true));
            return DeleteRecordAsync(id, null, "Delete?", () => Task.CompletedTask);
        }
    }

    [Test]
    public void It_opens_on_a_new_record_with_nothing_to_close()
    {
        using var notes = new Notes();

        var blank = notes.Tabs.All.Should().ContainSingle().Which;
        (blank.RecordId, blank.IsPreview, blank.Form.Starts).Should().Be((0, true, 1));
        notes.Form.Should().BeSameAs(blank.Form);
        notes.IsBlank(blank).Should().BeTrue();
        notes.CanClose(blank).Should().BeFalse();
    }

    [Test]
    public void One_typed_into_can_be_closed_and_so_can_one_beside_another()
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;

        blank.Form.HasUnsavedChanges = true;
        notes.CanClose(blank).Should().BeTrue();
        blank.Form.HasUnsavedChanges = false;
        notes.CanClose(blank).Should().BeFalse();

        blank.Form.HasUnsavedChanges = true;
        notes.OpenRecord(7);
        blank.Form.HasUnsavedChanges = false;
        notes.Tabs.All.Should().HaveCount(2, "the new one held changes");
        notes.CanClose(blank).Should().BeTrue();
    }

    [Test]
    public async Task The_last_tab_closed_leaves_a_new_record_just_started()
    {
        using var notes = new Notes();
        notes.OpenRecord(7);
        var closed = notes.Tabs.Active!;

        (await notes.CloseTabAsync(closed)).Should().BeTrue();

        closed.Form.IsDisposed.Should().BeTrue();
        var blank = notes.Tabs.All.Should().ContainSingle().Which;
        blank.Should().NotBeSameAs(closed);
        notes.IsBlank(blank).Should().BeTrue();
        (blank.Form.Starts, notes.Tabs.Active).Should().Be((1, blank));
    }

    [Test]
    public async Task The_record_showing_deleted_leaves_a_new_one()
    {
        using var notes = new Notes();
        notes.OpenRecord(7);

        await notes.DeleteAsync(7);

        notes.IsBlank(notes.Tabs.All.Should().ContainSingle().Which).Should().BeTrue();
    }

    [Test]
    public async Task A_tab_closed_with_others_open_leaves_no_new_record()
    {
        using var notes = new Notes();
        notes.OpenKept(7);
        notes.OpenKept(8);

        await notes.CloseTabAsync(notes.Tabs.Active!);

        notes.Tabs.All.Should().ContainSingle().Which.RecordId.Should().Be(7);
    }

    [Test]
    public void A_record_opened_in_a_tab_of_its_own_takes_the_untouched_new_ones_place()
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;

        notes.OpenKept(7);

        notes.Tabs.All.Should().ContainSingle().Which.Should().BeSameAs(blank);
        (blank.RecordId, blank.IsPreview).Should().Be((7, false));

        notes.OpenKept(8);
        notes.Tabs.All.Select(tab => (tab.RecordId, tab.IsPreview)).Should().Equal((7, false), (8, false));
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public void The_untouched_new_one_kept_by_a_double_click_still_gives_its_place(bool keep)
    {
        using var notes = new Notes();
        var blank = notes.Tabs.Active!;
        notes.Keep(blank);

        if (keep)
        {
            notes.OpenKept(7);
        }
        else
        {
            notes.OpenRecord(7);
        }

        notes.Tabs.All.Should().ContainSingle().Which.Should().BeSameAs(blank);
        (blank.RecordId, blank.IsPreview).Should().Be((7, !keep));
    }

    [Test]
    public async Task Opening_in_place_whats_picked_and_New_take_the_form_showing_once_its_changes_may_go()
    {
        using var notes = new Notes { OpensInPlace = true };
        var form = notes.Form!;
        notes.OpenRecord(7);
        form.HasUnsavedChanges = true;
        form.MayGo = false;

        notes.OpenRecord(8);
        await notes.StartNewAsync();
        await form.WhenIdleAsync();
        (form.RecordId, form.HasUnsavedChanges).Should().Be((7, true));

        form.MayGo = true;
        notes.OpenRecord(8);
        await Settle.UntilAsync(form, () => form.RecordId == 8);
        await notes.StartNewAsync();
        (notes.Form, form.RecordId, notes.Tabs.All.Count).Should().Be((form, 0, 1));

        notes.OpenRecord(8);
        await notes.DeleteAsync(8);
        (notes.Form, form.RecordId, form.IsDisposed).Should().Be((form, 0, false), "its tab is the window's");
        (notes.Tabs.IsDeleted(8), notes.Tabs.IsDeleted(7)).Should().Be((true, false));
    }

    [Test]
    public void The_window_has_a_new_record_for_each_tab_that_comes_to_the_view_and_lets_go_of_one()
    {
        using var notes = new Notes { OpensInPlace = true };
        var first = notes.ShowBlank(_ => false);
        notes.Tabs.All.Should().ContainSingle("the one it opened on is free").Which.Should().BeSameAs(first);

        var second = notes.ShowBlank(tab => tab == first);
        (notes.Tabs.Active, second.Form.Starts, notes.Tabs.All.Count).Should().Be((second, 1, 2));
        notes.OpenRecord(7);
        notes.ShowBlank(tab => tab == second).Should().BeSameAs(first);
        notes.OpenRecord(7);
        (notes.Tabs.Active, first.RecordId).Should().Be((second, 0), "a record shows in one tab");

        second.Form.HasUnsavedChanges = true;
        notes.Release(second);
        second.Form.IsDisposed.Should().BeTrue("the window has asked");
        notes.Tabs.All.Should().Equal(first);
    }

    [Test]
    public async Task A_view_that_starts_none_stays_empty()
    {
        using var notes = new Notes(showsBlank: false);
        notes.Tabs.All.Should().BeEmpty();
        notes.OpenKept(7);
        notes.CanClose(notes.Tabs.Active!).Should().BeTrue();

        await notes.CloseTabAsync(notes.Tabs.Active!);

        notes.Tabs.All.Should().BeEmpty();
        notes.Form.Should().BeNull();
    }
}
