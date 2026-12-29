using System.Collections.ObjectModel;
using System.Globalization;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.App;

/// <summary>What Find lists: a screen or an employee.</summary>
/// <param name="Address">Where it opens.</param>
/// <param name="Name">What's looked for in it.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Group">What it's under: a module, or a department.</param>
public sealed record FoundRecord(string Address, string Name, string Kind, string Group)
{
    /// <summary>Another name it's found by.</summary>
    public string? OtherName { get; init; }
}

/// <summary>
/// Find (Ctrl+K): one box over the names of the screens and of every employee, by name or Employee ID, whatever screen is
/// showing, and what's picked opened at its own address. The employees are read each time the dialog opens
/// (<see cref="LoadCommand"/>), so one added since is found.
/// </summary>
public sealed class QuickFindState : ScreenState
{
    /// <summary>The most matches listed: the best first, so a longer name can always be typed to reach the rest.</summary>
    public const int MostShown = 50;

    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly IEmployeeQueries _employees;
    private readonly CurrentUserState _user;
    private IReadOnlyList<FoundRecord> _records = [];

    public QuickFindState(IEmployeeQueries employees, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _employees = employees;
        _user = user;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
    }

    /// <summary>The app's screens, found by name as the employees are.</summary>
    public IReadOnlyList<FoundRecord> Screens { get; set; } = [];

    /// <summary>Reads every employee's name, then lists what <see cref="Query"/> matches.</summary>
    public ScreenCommand LoadCommand { get; }

    private string _query = string.Empty;

    /// <summary>What's typed: every word of it is somewhere in a match's name, ignoring case and accents.</summary>
    public string Query
    {
        get => _query;
        set
        {
            RaiseAndSetIfChanged(ref _query, value ?? string.Empty);
            Filter();
        }
    }

    /// <summary>What <see cref="Query"/> matches, best first (<see cref="Match"/>), at most <see cref="MostShown"/>.</summary>
    public ObservableCollection<FoundRecord> Results { get; } = [];

    private FoundRecord? _selectedResult;

    /// <summary>The match Enter opens: the best one each time the list changes, then wherever Up and Down move it.</summary>
    public FoundRecord? SelectedResult
    {
        get => _selectedResult;
        set => RaiseAndSetIfChanged(ref _selectedResult, value);
    }

    private string? _resultsNote;

    /// <summary>Under the list: that nothing matched, or that only the best are listed.</summary>
    public string? ResultsNote
    {
        get => _resultsNote;
        private set => RaiseAndSetIfChanged(ref _resultsNote, value);
    }

    /// <summary>
    /// The records whose names hold every word of <paramref name="query"/>, ignoring case and accents, best first: the name
    /// that's exactly it, then names starting with it, then names with a word starting with its first word, then the rest;
    /// among equals, by name. One with another name (<see cref="FoundRecord.OtherName"/>) goes by the better of the two.
    /// Nothing for a query of only spaces.
    /// </summary>
    public static IReadOnlyList<FoundRecord> Match(IEnumerable<FoundRecord> records, string query)
    {
        var wanted = query.Trim();
        var words = wanted.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var compare = CultureInfo.CurrentCulture.CompareInfo;
        int? RankOf(string? name) =>
            name is null || !words.All(word => compare.IndexOf(name, word, Loose) >= 0) ? null
            : compare.Compare(name, wanted, Loose) == 0 ? 0
            : compare.IsPrefix(name, wanted, Loose) ? 1
            : WordsOf(name).Any(w => compare.IsPrefix(w, words[0], Loose)) ? 2
            : 3;

        return
        [
            .. records
                .Select(r => (Record: r, Rank: (RankOf(r.Name), RankOf(r.OtherName)) switch
                {
                    (int name, int other) => Math.Min(name, other),
                    var (name, other) => name ?? other,
                }))
                .Where(m => m.Rank is not null)
                .OrderBy(m => m.Rank)
                .ThenBy(m => m.Record.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.Record.Address, StringComparer.Ordinal)
                .Select(m => m.Record),
        ];
    }

    private static string[] WordsOf(string name) =>
        name.Split([.. name.Where(c => !char.IsLetterOrDigit(c)).Distinct()], StringSplitOptions.RemoveEmptyEntries);

    // Those who have left are found on the Employees screen alone, where they're listed.
    private async Task LoadAsync()
    {
        var mayOpen = _user.CanView(Domain.Enums.AccessArea.Employees);
        var (employees, departments) = (_employees.ListAsync(mayOpen, CancellationToken.None), _employees.ListDepartmentsAsync(CancellationToken.None));
        await Task.WhenAll(employees, departments);
        var names = (await departments).ToDictionary(d => d.Id, d => d.Name);
        _records =
        [
            .. (await employees).Select(e => new FoundRecord(
                mayOpen ? FormattableString.Invariant($"employees/{e.Id}") : "schedule",
                e.DisplayName,
                "Employee",
                e.DepartmentId is { } id ? names.GetValueOrDefault(id, string.Empty) : string.Empty)
            {
                OtherName = e.Pin.ToString(CultureInfo.InvariantCulture),
            }),
        ];
        Filter();
    }

    private void Filter()
    {
        var matches = Match([.. Screens, .. _records], Query);
        Results.Clear();
        foreach (var match in matches.Take(MostShown))
        {
            Results.Add(match);
        }

        SelectedResult = Results.FirstOrDefault();
        ResultsNote = Query.Trim().Length == 0 ? null
            : matches.Count == 0 ? $"No matches for \"{Query.Trim()}\"."
            : matches.Count > MostShown ? $"Best {MostShown} of {matches.Count}. Refine the search."
            : null;
    }
}
