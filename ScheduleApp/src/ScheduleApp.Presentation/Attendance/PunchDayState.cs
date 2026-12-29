using System.Globalization;
using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Attendance;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Attendance;

/// <summary>A row of the day's punches: a stretch of work, from a punch to a punch. A tuple's punches are by their key.</summary>
public sealed record PairRow(PunchKey? In, PunchKey? Out)
{
    public static readonly PairRow Empty = new(null, null);

    public bool IsEmpty => In is null && Out is null;

    public PunchKey? this[PairingRole role] => role == PairingRole.In ? In : Out;

    public PairRow With(PairingRole role, PunchKey? punch) => role == PairingRole.In ? this with { In = punch } : this with { Out = punch };
}

/// <summary>
/// The punches of one employee's day, in a dialog over the calendar or the report. A flexible day's can be paired by hand, each
/// moved to where it belongs, with what the day comes to worked out as they move; any other day's are matched by its schedule,
/// and only shown. A manual entry is added, corrected or deleted here too, at once and not with the pairing's Save.
/// </summary>
public sealed class PunchDayState : ScreenState
{
    private const int MostUndone = 50;

    private readonly IAttendanceQueries _queries;
    private readonly IPunchEditor _editor;
    private readonly ManualEntryState _entry;
    private readonly CurrentUserState _user;
    private readonly List<List<PairRow>> _before = [];
    private Dictionary<PunchKey, AttendanceLog> _punches = [];
    private HashSet<PunchKey> _unpaired = [];
    private List<PairRow> _rows = [];
    private List<PairRow> _saved = [];

    /// <summary>The dialog a manual entry is typed in.</summary>
    public ManualEntryState Entry => _entry;

    public PunchDayState(IAttendanceQueries queries, IPunchEditor editor, ManualEntryState entry, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        (_queries, _editor, _entry, _user) = (queries, editor, entry, user);
        SaveCommand = new ScreenCommand(() => RunSafelyAsync(SaveAsync), () => MayPair && IsChanged);
        ResetCommand = new ScreenCommand(ResetAsync, () => MayPair && Day?.Places is not null);
        UndoCommand = ScreenCommand.Of(Undo, () => _before.Count > 0);
        AddRowCommand = ScreenCommand.Of(() => Change([.. _rows, PairRow.Empty]), () => MayPair);
        CloseCommand = new ScreenCommand(CloseAsync);
    }

    /// <summary>Raised when something of the day was saved, for the screen under it to read again.</summary>
    public event Action? Saved;

    public ScreenCommand SaveCommand { get; }

    /// <summary>Has the punches paired by their time again.</summary>
    public ScreenCommand ResetCommand { get; }

    public ScreenCommand UndoCommand { get; }

    public ScreenCommand AddRowCommand { get; }

    public ScreenCommand CloseCommand { get; }

    /// <summary>The day shown; null while the dialog is closed.</summary>
    public PunchDay? Day { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public bool IsFlexible => Day?.Day.Shape.ScheduleType == ScheduleType.Flexible;

    public bool MayEdit => _user.CanEdit(AccessArea.Attendance);

    /// <summary>Whether its punches can be moved: a flexible day's, by whoever may change attendance.</summary>
    public bool MayPair => IsFlexible && MayEdit;

    public string Title => Day is { } day
        ? $"{(MayPair ? "Punch Pairing" : "Punches")} — {day.EmployeeName}, {day.Day.Date.ToString("ddd, MMM d, yyyy", CultureInfo.CurrentCulture)}"
        : string.Empty;

    /// <summary>The rows, with an empty one last to move a punch to.</summary>
    public IReadOnlyList<PairRow> Rows => MayPair && _rows is not [.., { IsEmpty: true }] ? [.. _rows, PairRow.Empty] : _rows;

    /// <summary>What the day comes to as its punches are paired now.</summary>
    public AttendanceSummary? Result { get; private set; }

    public bool IsChanged => !Filled(_rows).SequenceEqual(Filled(_saved));

    public AttendanceLog? PunchOf(PunchKey? key) => key is { } known ? _punches.GetValueOrDefault(known) : null;

    /// <summary>Whether it's outside where the day looks for its punches: shown, and not counted.</summary>
    public bool IsOutside(PunchKey key) => Day is { } day && _punches.TryGetValue(key, out var punch) && !PunchCandidateWindows.IsCandidate(punch, day.Windows);

    public bool IsUnpaired(PunchKey key) => _unpaired.Contains(key);

    public Task OpenAsync(int pin, DateOnly date) => RunSafelyAsync(async () => Show(await _queries.GetPunchDayAsync(pin, date, CancellationToken.None)));

    /// <summary>
    /// Puts a punch at one end of a row. One already there moves on to the next place, and so does each it meets, until one
    /// lands in an empty place.
    /// </summary>
    public void Move(PunchKey punch, int row, PairingRole role)
    {
        if (!MayPair || row < 0 || row >= Rows.Count || Rows[row][role] == punch)
        {
            return;
        }

        List<PairRow> rows = [.. Rows.Select(r => new PairRow(r.In == punch ? null : r.In, r.Out == punch ? null : r.Out))];
        PunchKey? carried = punch;
        for (var (at, end) = (row, role); carried is not null; (at, end) = end == PairingRole.In ? (at, PairingRole.Out) : (at + 1, PairingRole.In))
        {
            if (at == rows.Count)
            {
                rows.Add(PairRow.Empty);
            }

            var met = rows[at][end];
            rows[at] = rows[at].With(end, carried);
            carried = met;
        }

        Change(rows);
    }

    /// <summary>Asks for a manual entry for one end of a row, and puts it there.</summary>
    public Task AddEntryAsync(int row, PairingRole role) => RunSafelyAsync(async () =>
    {
        if (Day is not { } day)
        {
            return;
        }

        var beside = PunchOf(row < Rows.Count ? Rows[row][role == PairingRole.In ? PairingRole.Out : PairingRole.In] : null);
        var punchType = role == PairingRole.In ? PunchTypeLabel.ClockIn : PunchTypeLabel.ClockOut;
        TimeOnly? suggested = beside is null ? null : TimeOnly.FromDateTime(beside.Timestamp);
        if (await _entry.AskAsync(new(0, day.Pin, day.EmployeeName, day.Day.Date, suggested, punchType, null, true, PlaceTime)) is not { } saved)
        {
            return;
        }

        // Where it was asked for, though by its time it might be paired elsewhere.
        await ReadAgainAsync(new(saved.Id, true), row, role);
    });

    public Task EditEntryAsync(PunchKey key) => RunSafelyAsync(async () =>
    {
        if (Day is { } day && PunchOf(key) is { } punch
            && await _entry.AskAsync(new(
                punch.Id, day.Pin, day.EmployeeName, day.Day.Date, TimeOnly.FromDateTime(punch.Timestamp), punch.PunchType, punch.Reason, true, PlaceTime)) is not null)
        {
            await ReadAgainAsync(null, 0, default);
        }
    });

    public Task DeleteEntryAsync(PunchKey key) => PunchOf(key) is { } punch
        ? RunWithConfirmationAsync(
            $"Delete the manual entry at {punch.Timestamp.ToString("t", CultureInfo.CurrentCulture)}?",
            async () =>
            {
                await _editor.DeleteManualAsync(punch.Id, CancellationToken.None);
                await ReadAgainAsync(null, 0, default);
            })
        : Task.CompletedTask;

    private void Show(PunchDay day)
    {
        _punches = day.Punches.ToDictionary(PunchKey.Of);
        _rows = RowsOf(day);
        _saved = [.. _rows];
        _before.Clear();
        Day = day;
        Recalculate();
    }

    // As the calculation pairs them; those outside the day's windows after, each in a row of its own.
    private static List<PairRow> RowsOf(PunchDay day)
    {
        List<AttendanceLog> inside = [.. day.Punches.Where(p => PunchCandidateWindows.IsCandidate(p, day.Windows)).OrderBy(p => p.Timestamp)];
        List<PairRow> rows = [];
        if (day.Places is { } places)
        {
            var named = places.GroupBy(p => new PunchKey(p.PunchId, p.IsManualPunch)).ToDictionary(g => g.Key, g => (g.Last().SegmentIndex, g.Last().Role));
            foreach (var stretch in FlexiblePairingBuilder.PlaceFromOverride(inside, named).GroupBy(p => p.SegmentIndex).OrderBy(g => g.Key))
            {
                var ins = End(stretch, PairingRole.In);
                var outs = End(stretch, PairingRole.Out);
                rows.AddRange(Enumerable.Range(0, Math.Max(ins.Count, outs.Count)).Select(i => new PairRow(At(ins, i), At(outs, i))));
            }
        }
        else
        {
            var pairing = FlexiblePairingBuilder.BuildDefault(
                FlexibleDayPunches.Normalize(inside, day.Policy), day.Policy.FlexibleMinimumBreakGap);
            rows.AddRange(pairing.Pairs.Select(p => new PairRow(PunchKey.Of(p.In), PunchKey.Of(p.Out))));
            rows.AddRange(pairing.Unpaired.Select(p => new PairRow(PunchKey.Of(p), null)));

            // The second taps, which the calculation leaves out: there to be seen, and to be put to use.
            var placed = rows.SelectMany(r => new[] { r.In, r.Out }).ToHashSet();
            rows.AddRange(inside.Where(p => !placed.Contains(PunchKey.Of(p))).Select(p => new PairRow(PunchKey.Of(p), null)));
        }

        rows.AddRange(day.Punches.Except(inside).OrderBy(p => p.Timestamp).Select(p => new PairRow(PunchKey.Of(p), null)));
        return rows;

        static List<PunchKey> End(IEnumerable<PunchPlacement> stretch, PairingRole role) =>
            [.. stretch.Where(p => p.Role == role).OrderBy(p => p.Punch.Timestamp).Select(p => PunchKey.Of(p.Punch))];

        static PunchKey? At(List<PunchKey> keys, int i) => i < keys.Count ? keys[i] : null;
    }

    private void Change(List<PairRow> rows)
    {
        _before.Add(_rows);
        if (_before.Count > MostUndone)
        {
            _before.RemoveAt(0);
        }

        _rows = rows;
        Recalculate();
    }

    private void Undo()
    {
        _rows = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        Recalculate();
    }

    private void Recalculate()
    {
        Result = null;
        _unpaired = [];
        if (Day is { } day && IsFlexible)
        {
            var schedule = day.Day.Shape.ToEntry(day.Pin, day.Day.Date);
            var isAutomatic = day.Places is null && !IsChanged;
            DayPunchPairing? pairing = isAutomatic
                ? null
                : new()
                {
                    EmployeeId = day.Pin,
                    Date = day.Day.Date,
                    Slots = [.. PlacesNow().Select(p => new DayPunchPairingSlot { PunchId = p.PunchId, IsManualPunch = p.IsManualPunch, SegmentIndex = p.SegmentIndex, Role = p.Role })],
                };
            List<AttendanceLog> inside = [.. day.Punches.Where(p => PunchCandidateWindows.IsCandidate(p, day.Windows)).OrderBy(p => p.Timestamp)];
            Result = new AttendanceSummary { ScheduleType = ScheduleType.Flexible, Span = schedule.WorkTimeHours, Status = PunchStatus.Absent };
            var counted = isAutomatic ? FlexibleDayPunches.Normalize(inside, day.Policy) : inside;
            if (counted.Count > 0)
            {
                var pairs = pairing is null
                    ? FlexiblePairingBuilder.BuildDefault(counted, day.Policy.FlexibleMinimumBreakGap)
                    : FlexiblePairingBuilder.BuildFromOverride(counted, FlexiblePairingBuilder.PlacesIn(pairing));
                FlexibleShift.Populate(Result, pairs, schedule, day.Policy, counted);
                _unpaired = [.. pairs.Unpaired.Select(PunchKey.Of)];
            }
        }

        RaisePropertyChanged(nameof(Rows));
        RaisePropertyChanged(nameof(Result));
        SaveCommand.Refresh();
        UndoCommand.Refresh();
    }

    // The pairing as it's kept: the day's own punches alone, the stretches numbered with no gap.
    private List<PunchPlace> PlacesNow() =>
    [
        .. Filled(_rows).Select(r => new PairRow(Inside(r.In), Inside(r.Out))).Where(r => !r.IsEmpty)
            .SelectMany((r, i) => new[] { Place(r.In, i, PairingRole.In), Place(r.Out, i, PairingRole.Out) }).OfType<PunchPlace>(),
    ];

    private PunchKey? Inside(PunchKey? key) => key is { } known && !IsOutside(known) ? known : null;

    private static PunchPlace? Place(PunchKey? key, int segment, PairingRole role) => key is { } k ? new(k.PunchId, k.IsManual, segment, role) : null;

    private static IEnumerable<PairRow> Filled(IEnumerable<PairRow> rows) => rows.Where(r => !r.IsEmpty);

    private async Task SaveAsync()
    {
        if (Day is not { } day)
        {
            return;
        }

        await _editor.SavePairingAsync(new(day.Pin, day.Day.Date, PlacesNow()), CancellationToken.None);
        Day = null;
        Saved?.Invoke();
    }

    private Task ResetAsync() => Day is { } day
        ? RunWithConfirmationAsync(
            "Pair these punches by their time again? The pairing set by hand is thrown away.",
            async () =>
            {
                await _editor.ResetPairingAsync(day.Pin, day.Day.Date, CancellationToken.None);
                Day = null;
                Saved?.Invoke();
            })
        : Task.CompletedTask;

    private async Task CloseAsync()
    {
        if (MayPair && !await AskAboutUnsavedChangesAsync(IsChanged, "the punch pairing", async () =>
        {
            await SaveCommand.ExecuteAsync();
            return Day is null;
        }, null))
        {
            return;
        }

        Day = null;
    }

    // An entry is saved at once: the pairing being made stays as it is, less one deleted, and with one added where it was asked for.
    private async Task ReadAgainAsync(PunchKey? added, int row, PairingRole role)
    {
        if (Day is not { } day)
        {
            return;
        }

        var fresh = await _queries.GetPunchDayAsync(day.Pin, day.Day.Date, CancellationToken.None);
        var (rows, wasChanged) = (_rows, IsChanged);
        Show(fresh);
        if (MayPair && (wasChanged || added is not null))
        {
            _rows = [.. rows.Select(r => new PairRow(Known(r.In), Known(r.Out)))];
            if (added is { } punch && _punches.ContainsKey(punch))
            {
                while (_rows.Count <= row)
                {
                    _rows.Add(PairRow.Empty);
                }

                _rows[row] = _rows[row].With(role, punch);
            }

            var placed = _rows.SelectMany(r => new[] { r.In, r.Out }).ToHashSet();
            _rows.AddRange(_punches.Keys.Where(k => !placed.Contains(k)).Select(k => new PairRow(k, null)));
            Recalculate();
        }

        Saved?.Invoke();

        PunchKey? Known(PunchKey? key) => key is { } k && _punches.ContainsKey(k) ? k : null;
    }

    // A time typed is the day's, or the next day's when that's the one among the punches shown: 1 AM of a shift from 8 PM.
    private DateTime PlaceTime(TimeOnly time)
    {
        var day = Day!;
        var (same, next) = (day.Day.Date.ToDateTime(time), day.Day.Date.AddDays(1).ToDateTime(time));
        return (same < day.ShownFrom || same > day.ShownTo) && next >= day.ShownFrom && next <= day.ShownTo ? next : same;
    }
}
