using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.App;
using ScheduleApp.UseCases.PunchClocks;
using Tinapayan.Shared.Presentation.Screens;
using ILogger = Serilog.ILogger;

namespace ScheduleApp.Presentation.PunchClocks;

/// <summary>The Punch Clocks screen: the clocks that send their punches to the server, what they sent lately, and what to have one do.</summary>
public sealed class PunchClocksState : ScreenState
{
    private readonly CurrentUserState _user;
    private readonly IPunchClocks _clocks;

    public PunchClocksState(IPunchClocks clocks, CurrentUserState user, ILogger logger)
        : base(logger)
    {
        _user = user;
        _clocks = clocks;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        FetchCommand = new ScreenCommand(() => RunSafelyAsync(FetchAsync));
        SendPunchesCommand = new ScreenCommand(() => SendAsync(ClockAction.SendPunches), () => Picked is not null);
        CheckCommand = new ScreenCommand(() => SendAsync(ClockAction.Check), () => Picked is not null);
        StartOverCommand = new ScreenCommand(
            () => RunWithConfirmationAsync($"Have {Picked?.SerialNumber} send all its punches again? Those here already aren't added twice.", () => SendNowAsync(ClockAction.StartOver)),
            () => Picked is not null);
        RestartCommand = new ScreenCommand(
            () => RunWithConfirmationAsync($"Restart {Picked?.SerialNumber}? No one can punch in for a minute or so.", () => SendNowAsync(ClockAction.Restart)),
            () => Picked is not null);
    }

    public ScreenCommand LoadCommand { get; }

    /// <summary>Reads the clock in Settings over the network, for one that doesn't send its own.</summary>
    public ScreenCommand FetchCommand { get; }

    /// <summary>Has the clock picked send the punches of the days from <see cref="From"/> to <see cref="To"/> again.</summary>
    public ScreenCommand SendPunchesCommand { get; }

    public ScreenCommand CheckCommand { get; }

    public ScreenCommand StartOverCommand { get; }

    public ScreenCommand RestartCommand { get; }

    public bool MayEdit => _user.CanEdit(AccessArea.PunchClocks);

    /// <summary>What to type into a clock as its server; null when the server takes no uploads.</summary>
    public string? Address { get; private set => RaiseAndSetIfChanged(ref field, value); }

    public TableRows<ConnectedClock> Clocks { get; } = [];

    public TableRows<ClockActivity> Activity { get; } = [];

    public ConnectedClock? Picked { get; set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>The first day to be sent again; null for from the start.</summary>
    public DateOnly? From { get; set => RaiseAndSetIfChanged(ref field, value); }

    /// <summary>The last; null for up to now.</summary>
    public DateOnly? To { get; set => RaiseAndSetIfChanged(ref field, value); }

    private async Task LoadAsync()
    {
        var status = await _clocks.GetStatusAsync(CancellationToken.None);
        Address = status.Address;
        Clocks.ReplaceWith(status.Clocks);
        Activity.ReplaceWith(status.Activity);
        Picked = Clocks.FirstOrDefault(c => c.SerialNumber == Picked?.SerialNumber) ?? (Clocks is [var only] ? only : null);
    }

    private Task SendAsync(ClockAction action) => RunSafelyAsync(() => SendNowAsync(action));

    private async Task SendNowAsync(ClockAction action)
    {
        if (Picked is not { } clock)
        {
            return;
        }

        var isForDays = action == ClockAction.SendPunches;
        await _clocks.SendAsync(new(clock.SerialNumber, action, isForDays ? From : null, isForDays ? To : null), CancellationToken.None);
        await LoadAsync();
        SuccessMessage = "Sent. The clock does it the next time it asks, usually within a minute.";
    }

    private async Task FetchAsync()
    {
        var fetched = await _clocks.FetchAsync(CancellationToken.None);
        SuccessMessage = $"{fetched.Added:N0} new, of {fetched.Total:N0} punches.";
    }
}
