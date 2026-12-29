using System.Globalization;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Presentation.Screens;

namespace ScheduleApp.Presentation.Employees;

/// <summary>A department of the staff list, with those of its employees the search leaves.</summary>
/// <param name="DepartmentId">Null for the employees in none.</param>
public sealed record StaffGroup(int? DepartmentId, string Name, IReadOnlyList<EmployeeListItem> Employees);

/// <summary>
/// The staff list beside the calendar, the reports and the payroll: everyone who hasn't left, by department, one of them picked
/// by a click or any number ticked. Ticks win: while there are any, what the screen does is for those ticked, and a click on a
/// name takes them off again.
/// </summary>
public sealed class StaffPicker(IEmployeeQueries employees) : ObservableState
{
    /// <summary>What the employees in no department are listed under.</summary>
    public const string NoDepartment = "Unassigned";

    private readonly HashSet<int> _ticked = [];
    private readonly HashSet<string> _closed = new(StringComparer.CurrentCultureIgnoreCase);
    private IReadOnlyList<DepartmentDetail> _departments = [];
    private EmployeeListItem? _picked;
    private string _search = string.Empty;

    /// <summary>Raised when who's picked or ticked has changed.</summary>
    public event Action? ChoiceChanged;

    /// <summary>Everyone who hasn't left, by name.</summary>
    public IReadOnlyList<EmployeeListItem> Employees { get; private set; } = [];

    /// <summary>The one a click picked; null for none.</summary>
    public EmployeeListItem? Picked => _picked;

    /// <summary>Those ticked, by name.</summary>
    public IReadOnlyList<EmployeeListItem> Ticked => [.. Employees.Where(e => _ticked.Contains(e.Pin))];

    /// <summary>Those the screen's actions are for: the ones ticked, or else the one picked.</summary>
    public IReadOnlyList<EmployeeListItem> Chosen => _ticked.Count > 0 ? Ticked : _picked is { } one ? [one] : [];

    /// <summary>The same by Employee ID; null for no one chosen, which a report takes as everyone.</summary>
    public IReadOnlyList<int>? ChosenPins => Chosen is { Count: > 0 } chosen ? [.. chosen.Select(e => e.Pin)] : null;

    /// <summary>Employee IDs, names or departments, with commas between: any of them finds an employee.</summary>
    public string Search
    {
        get => _search;
        set => RaiseAndSetIfChanged(ref _search, value ?? string.Empty);
    }

    /// <summary>The departments with an employee the search leaves, in the order they're kept in, and last those in none.</summary>
    public IReadOnlyList<StaffGroup> Groups =>
    [
        .. _departments.Select(d => (Id: (int?)d.Id, d.Name)).Append((Id: null, Name: NoDepartment))
            .Select(d => new StaffGroup(d.Id, d.Name, [.. Employees.Where(e => e.DepartmentId == d.Id && Finds(e, d.Name))]))
            .Where(g => g.Employees.Count > 0),
    ];

    public string DepartmentOf(EmployeeListItem employee) =>
        _departments.FirstOrDefault(d => d.Id == employee.DepartmentId)?.Name ?? NoDepartment;

    /// <summary>Whether a department's employees show: always while something's looked for.</summary>
    public bool IsOpen(StaffGroup group) => _search.Trim().Length > 0 || !_closed.Contains(group.Name);

    public void Toggle(StaffGroup group)
    {
        if (!_closed.Remove(group.Name))
        {
            _closed.Add(group.Name);
        }

        RaisePropertyChanged(nameof(Groups));
    }

    public bool IsTicked(EmployeeListItem employee) => _ticked.Contains(employee.Pin);

    /// <summary>Whether all of a department's that show are ticked; null for some of them.</summary>
    public bool? IsTicked(StaffGroup group) => group.Employees.Count(IsTicked) switch
    {
        0 => false,
        var ticked when ticked == group.Employees.Count => true,
        _ => null,
    };

    public void Pick(EmployeeListItem? employee)
    {
        if (_picked?.Pin == employee?.Pin && _ticked.Count == 0)
        {
            return;
        }

        _picked = employee;
        _ticked.Clear();
        RaiseChoice();
    }

    public void Tick(EmployeeListItem employee, bool isTicked) => Tick([employee], isTicked);

    /// <summary>Ticks, or clears, everyone of a department who shows.</summary>
    public void Tick(StaffGroup group, bool isTicked) => Tick(group.Employees, isTicked);

    public void TickPins(IEnumerable<int> pins)
    {
        _ticked.Clear();
        _ticked.UnionWith(pins.Intersect(Employees.Select(e => e.Pin)));
        RaiseChoice();
    }

    public void ClearTicks() => TickPins([]);

    /// <summary>Reads the employees and departments again, keeping whoever is still there picked and ticked.</summary>
    /// <param name="except">Employee IDs left out of the list; null for none.</param>
    public async Task LoadAsync(CancellationToken cancellationToken, IReadOnlyCollection<int>? except = null)
    {
        var (list, departments) = (employees.ListAsync(withBlacklisted: false, cancellationToken), employees.ListDepartmentsAsync(cancellationToken));
        await Task.WhenAll(list, departments);
        (Employees, _departments) = ([.. (await list).Where(e => except?.Contains(e.Pin) != true)], await departments);
        var before = (_picked?.Pin, _ticked.Count);
        _picked = Employees.FirstOrDefault(e => e.Pin == _picked?.Pin);
        _ticked.IntersectWith(Employees.Select(e => e.Pin));
        RaisePropertyChanged(nameof(Groups));
        if ((_picked?.Pin, _ticked.Count) != before)
        {
            RaiseChoice();
        }
    }

    private void Tick(IEnumerable<EmployeeListItem> ones, bool isTicked)
    {
        var pins = ones.Select(e => e.Pin);
        if (isTicked)
        {
            _ticked.UnionWith(pins);
        }
        else
        {
            _ticked.ExceptWith(pins);
        }

        RaiseChoice();
    }

    private void RaiseChoice()
    {
        RaisePropertyChanged(nameof(Chosen));
        ChoiceChanged?.Invoke();
    }

    private bool Finds(EmployeeListItem employee, string department)
    {
        var terms = _search.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return terms.Length == 0 || terms.Any(term => int.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var pin)
            ? employee.Pin == pin
            : Has(employee.DisplayName, term) || Has($"{employee.FirstName} {employee.LastName}", term) || Has(department, term));
    }

    private static bool Has(string text, string term) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, term, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
