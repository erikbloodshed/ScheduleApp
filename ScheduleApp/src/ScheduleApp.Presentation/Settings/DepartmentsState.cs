using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Employees;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Settings;

/// <summary>Settings → Departments: what the employees are listed under. Each is saved as it's added or renamed.</summary>
public sealed class DepartmentsState : ScreenState
{
    private readonly CurrentUserState _user;
    private readonly IEmployeeQueries _queries;
    private readonly IEmployeeEditor _editor;

    public DepartmentsState(IEmployeeQueries queries, IEmployeeEditor editor, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _user = user;
        (_queries, _editor) = (queries, editor);
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync), () => NewName.Trim().Length > 0);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand AddCommand { get; }

    /// <summary>Output: a department's new name; null to leave it.</summary>
    public Interaction<TextPromptRequest, string?> AskName { get; } = new();

    public bool MayEdit => _user.CanEdit(AccessArea.Employees);

    public TableRows<DepartmentDetail> Departments { get; } = [];

    public string NewName { get; set => RaiseAndSetIfChanged(ref field, value ?? string.Empty); } = string.Empty;

    public Task RenameAsync(DepartmentDetail department) => RunSafelyAsync(async () =>
    {
        if (await AskName.Handle(new("Rename Department", "Name", department.Name)) is { } name)
        {
            await _editor.SaveDepartmentAsync(department with { Name = name }, CancellationToken.None);
            await LoadAsync();
        }
    });

    public Task DeleteAsync(DepartmentDetail department) => RunWithConfirmationAsync(
        $"Delete {department.Name}? Its employees stay, in no department.",
        async () =>
        {
            await _editor.DeleteDepartmentAsync(department.Id, CancellationToken.None);
            await LoadAsync();
            SuccessMessage = $"{department.Name} deleted.";
        });

    private async Task AddAsync()
    {
        await _editor.SaveDepartmentAsync(new(0, NewName), CancellationToken.None);
        var name = NewName.Trim();
        NewName = string.Empty;
        await LoadAsync();
        SuccessMessage = $"{name} added.";
    }

    private async Task LoadAsync() => Departments.ReplaceWith(await _queries.ListDepartmentsAsync(CancellationToken.None));
}
