using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Employees;

/// <summary>
/// The Employees screen: everyone down the left, the one picked in a form beside them, saved as a whole. Someone who has left is
/// marked so and stays, out of every other screen's list. A workbook of them can be brought in, or saved.
/// </summary>
public sealed class EmployeesState : ScreenState, IUnsavedChangesScreen, IOpenForms, IRecordScreen, IRevertScreen
{
    private readonly IEmployeeQueries _queries;
    private readonly IEmployeeEditor _editor;
    private EmployeeDetail _saved = new();
    private Task _saving = Task.CompletedTask;

    /// <summary>The employee an address named before the list was read.</summary>
    private int? _wanted;

    public EmployeesState(IEmployeeQueries queries, IEmployeeEditor editor, ILogger logger)
        : base(logger)
    {
        (_queries, _editor) = (queries, editor);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        NewCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            if (await ResolveUnsavedChangesAsync(revert: false))
            {
                Show(new());
            }
        }));
        SaveCommand = new ScreenCommand(() => _saving = RunSafelyAsync(SaveAsync), () => HasUnsavedChanges);
        RevertCommand = ScreenCommand.Of(() => Show(_saved), () => HasUnsavedChanges);
        DeleteCommand = new ScreenCommand(DeleteAsync, () => Form.Id != 0);
        BlacklistCommand = new ScreenCommand(() => RunSafelyAsync(BlacklistAsync), () => Form.Id != 0 && !HasUnsavedChanges);
        ImportCommand = new ScreenCommand(() => RunSafelyAsync(ImportAsync));
        ExportCommand = new ScreenCommand(() => RunSafelyAsync(ExportAsync), () => Employees.Count > 0);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand NewCommand { get; }

    public ScreenCommand SaveCommand { get; }

    public ScreenCommand RevertCommand { get; }

    public ScreenCommand DeleteCommand { get; }

    /// <summary>Marks the one in the form as having left, or as back.</summary>
    public ScreenCommand BlacklistCommand { get; }

    public ScreenCommand ImportCommand { get; }

    public ScreenCommand ExportCommand { get; }

    /// <summary>Output: the rows of the workbook the user chose; null when none was.</summary>
    public Interaction<string, IReadOnlyList<EmployeeImportRow>?> ChooseWorkbook { get; } = new();

    /// <summary>Input: everyone with their pay. Output: where the workbook was saved; null when it wasn't.</summary>
    public Interaction<EmployeeSheet, string?> SaveWorkbook { get; } = new();

    public IReadOnlyList<EmployeeListItem> Employees { get; private set; } = [];

    public IReadOnlyList<DepartmentDetail> Departments { get; private set; } = [];

    private string _search = string.Empty;

    /// <summary>Part of a name, a department or an Employee ID.</summary>
    public string Search
    {
        get => _search;
        set => RaiseAndSetIfChanged(ref _search, value ?? string.Empty);
    }

    private bool _showLeft;

    /// <summary>Whether those who have left are listed too.</summary>
    public bool ShowLeft
    {
        get => _showLeft;
        set => RaiseAndSetIfChanged(ref _showLeft, value);
    }

    /// <summary>Those the search and <see cref="ShowLeft"/> leave.</summary>
    public IReadOnlyList<EmployeeListItem> Listed =>
        [.. Employees.Where(e => (ShowLeft || !e.IsBlacklisted) && $"{e.Pin} {e.DisplayName} {DepartmentOf(e.DepartmentId)}".Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase))];

    private EmployeeDetail _form = new();

    /// <summary>What the form holds: a record, each edit another one, so it's unsaved while it isn't the one saved.</summary>
    public EmployeeDetail Form
    {
        get => _form;
        set => RaiseAndSetIfChanged(ref _form, value);
    }

    public bool HasUnsavedChanges => Form != _saved;

    IReadOnlyList<IUnsavedChangesScreen> IOpenForms.OpenForms => [this];

    public string FormTitle => _saved.Id == 0 ? "New Employee" : NameOf(_saved);

    public string DepartmentOf(int? id) => Departments.FirstOrDefault(d => d.Id == id)?.Name ?? StaffPicker.NoDepartment;

    public Task PickAsync(EmployeeListItem employee) => OpenAsync(employee.Id);

    /// <summary>Shows an employee in the form, once the one there may be left. One picked already is left as it is.</summary>
    public Task OpenAsync(int id) => _saved.Id == id
        ? Task.CompletedTask
        : RunSafelyAsync(async () =>
        {
            if (await ResolveUnsavedChangesAsync(revert: false))
            {
                Show(await _queries.GetAsync(id, CancellationToken.None));
            }
        });

    /// <summary>Opens the one an address names, at the end of the load if that's still to come.</summary>
    public Task OpenFromAddressAsync(int id)
    {
        if (Employees.Count > 0)
        {
            return OpenAsync(id);
        }

        _wanted = id;
        return Task.CompletedTask;
    }

    public bool OpenByName(string text)
    {
        if (RecordNameMatch.Best(Employees, e => e.DisplayName, text) is not { } found)
        {
            return false;
        }

        _ = OpenAsync(found.Id);
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>Waits for a Save still running first: asked meanwhile, its Yes would save a second time.</remarks>
    public async Task<bool> ResolveUnsavedChangesAsync(bool revert)
    {
        if (HasUnsavedChanges)
        {
            await _saving;
        }

        return await AskAboutUnsavedChangesAsync(
            HasUnsavedChanges,
            Form.LastName.Trim().Length > 0 ? NameOf(Form) : "New Employee",
            async () =>
            {
                await SaveCommand.ExecuteAsync();
                return !HasUnsavedChanges;
            },
            revert ? () => RevertCommand.ExecuteAsync() : null);
    }

    private static string NameOf(EmployeeDetail employee) => string.Join(", ", new[] { employee.LastName.Trim(), employee.FirstName.Trim() }.Where(name => name.Length > 0));

    private void Show(EmployeeDetail employee)
    {
        _saved = employee;
        Form = employee;
        RaisePropertyChanged(nameof(FormTitle));
    }

    // What another PC saved shows in the form only while nothing is typed there; a Save over it is refused otherwise.
    private async Task LoadAsync()
    {
        var (list, departments) = (_queries.ListAsync(withBlacklisted: true, CancellationToken.None), _queries.ListDepartmentsAsync(CancellationToken.None));
        await Task.WhenAll(list, departments);
        (Employees, Departments) = (await list, await departments);
        RaisePropertyChanged(nameof(Listed));
        var open = _wanted ?? _saved.Id;
        _wanted = null;
        if (open == 0 || HasUnsavedChanges)
        {
            return;
        }

        Show(Employees.Any(e => e.Id == open) ? await _queries.GetAsync(open, CancellationToken.None) : new());
    }

    private async Task SaveAsync()
    {
        var sent = Form;
        var id = await _editor.SaveAsync(new(sent, SavedVersionRules.OpenedAs(sent.UpdatedAt)), CancellationToken.None);
        var kept = await _queries.GetAsync(id, CancellationToken.None);

        // Typed in while it saved: that stays, over what's saved now.
        var typedSince = Form != sent;
        _saved = kept;
        Form = typedSince ? Form with { Id = kept.Id, UpdatedAt = kept.UpdatedAt } : kept;
        RaisePropertyChanged(nameof(FormTitle));
        await LoadAsync();
        SuccessMessage = $"{NameOf(kept)} saved.";
    }

    private Task DeleteAsync()
    {
        var (id, name) = (_saved.Id, NameOf(_saved));
        return RunWithConfirmationAsync(
            $"Delete {name} and their schedule? Their punches and payroll lines stay. Someone who has left is better marked so.",
            async () =>
            {
                await _editor.DeleteAsync(id, CancellationToken.None);
                Show(new());
                await LoadAsync();
                SuccessMessage = $"{name} deleted.";
            });
    }

    private async Task BlacklistAsync()
    {
        var (id, name, left) = (_saved.Id, NameOf(_saved), !_saved.IsBlacklisted);
        await _editor.SetBlacklistedAsync(id, left, CancellationToken.None);
        await LoadAsync();
        SuccessMessage = left ? $"{name} marked as having left." : $"{name} is back.";
    }

    private async Task ImportAsync()
    {
        if (await ChooseWorkbook.Handle("Employees") is not { } rows)
        {
            return;
        }

        if (rows.Count == 0)
        {
            throw new BusinessRuleException("That workbook has no employees.");
        }

        var count = await _editor.ImportAsync(new(rows), CancellationToken.None);
        await LoadAsync();
        SuccessMessage = count == 1 ? "1 employee brought in." : $"{count} employees brought in.";
    }

    private async Task ExportAsync()
    {
        List<EmployeeDetail> all = [];
        foreach (var batch in Employees.Where(e => !e.IsBlacklisted).Chunk(8))
        {
            all.AddRange(await Task.WhenAll(batch.Select(e => _queries.GetAsync(e.Id, CancellationToken.None))));
        }

        if (await SaveWorkbook.Handle(new(all, Departments)) is { } path)
        {
            SuccessMessage = $"Saved {Path.GetFileName(path)} in {Path.GetDirectoryName(path)}.";
        }
    }
}

/// <summary>What the employees' workbook is made of.</summary>
public sealed record EmployeeSheet(IReadOnlyList<EmployeeDetail> Employees, IReadOnlyList<DepartmentDetail> Departments);
