using ScheduleApp.ApplicationCore.Attendance;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.Schedules;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.Schedules;

/// <summary>The Holidays screen: the company's holidays, a year at a time, each saved as it's added or renamed.</summary>
public sealed class HolidaysState : ScreenState
{
    private readonly IHolidayEditor _editor;
    private readonly CurrentUserState _user;
    private IReadOnlyList<HolidayDetail> _all = [];

    public HolidaysState(IHolidayEditor editor, CurrentUserState user, TimeProvider clock, ILogger logger)
        : base(logger)
    {
        (_editor, _user) = (editor, user);
        Year = clock.GetLocalNow().Year;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        PreviousYearCommand = ScreenCommand.Of(() => ShowYear(Year - 1));
        NextYearCommand = ScreenCommand.Of(() => ShowYear(Year + 1));
        AddCommand = new ScreenCommand(() => RunSafelyAsync(AddAsync), () => MayEdit && Date is not null);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand PreviousYearCommand { get; }

    public ScreenCommand NextYearCommand { get; }

    public ScreenCommand AddCommand { get; }

    /// <summary>Output: a holiday's new name; null to leave it.</summary>
    public Interaction<TextPromptRequest, string?> AskName { get; } = new();

    public bool MayEdit => _user.CanEdit(AccessArea.Schedule);

    public int Year { get; private set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>The year's, by date.</summary>
    public TableRows<HolidayDetail> Holidays { get; } = [];

    /// <summary>The new one's.</summary>
    public DateOnly? Date { get; set => RaiseAndSetIfChanged(ref field, value); }

    /// <inheritdoc cref="Date"/>
    public string Name { get; set => RaiseAndSetIfChanged(ref field, value ?? string.Empty); } = string.Empty;

    /// <inheritdoc cref="Date"/>
    public HolidayKind Kind { get; set => RaiseAndSetIfChanged(ref field, value); }

    public Task SetKindAsync(HolidayDetail holiday, HolidayKind kind) => RunWithConfirmationAsync(
        $"Make {holiday.Name} a {kind.ToText().ToLowerInvariant()}? {kind.ToNote()} Everyone's pay for the day changes.",
        async () =>
        {
            await _editor.SaveAsync(holiday with { Kind = kind }, CancellationToken.None);
            await LoadAsync();
        });

    public Task RenameAsync(HolidayDetail holiday) => RunSafelyAsync(async () =>
    {
        if (await AskName.Handle(new("Rename Holiday", "Name", holiday.Name)) is { } name)
        {
            await _editor.SaveAsync(holiday with { Name = name }, CancellationToken.None);
            await LoadAsync();
        }
    });

    public Task DeleteAsync(HolidayDetail holiday) => RunWithConfirmationAsync(
        $"Remove {holiday.Name}? Everyone's pay for the day changes.",
        async () =>
        {
            await _editor.DeleteAsync(holiday.Id, CancellationToken.None);
            await LoadAsync();
            SuccessMessage = $"{holiday.Name} removed.";
        });

    private void ShowYear(int year)
    {
        Year = year;
        Holidays.ReplaceWith(_all.Where(h => h.Date.Year == year).OrderBy(h => h.Date));
    }

    private async Task LoadAsync()
    {
        _all = await _editor.ListAsync(CancellationToken.None);
        ShowYear(Year);
    }

    private async Task AddAsync()
    {
        var date = Date ?? throw new BusinessRuleException("Give the holiday a date.");
        await _editor.SaveAsync(new(0, date, Name, Kind), CancellationToken.None);
        var name = Name.Trim();
        (Date, Name, Kind) = (null, string.Empty, HolidayKind.Regular);
        _all = await _editor.ListAsync(CancellationToken.None);
        ShowYear(date.Year);
        SuccessMessage = $"{name} added.";
    }
}
