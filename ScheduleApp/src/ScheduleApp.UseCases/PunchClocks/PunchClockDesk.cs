using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.PunchClocks;

/// <summary>The punch clocks: which are connected, and having one send its punches, for who has the right to Punch Clocks.</summary>
public interface IPunchClocks
{
    Task<PunchClockStatus> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>Has a connected clock do something the next time it asks, some seconds from now.</summary>
    Task SendAsync(PunchClockCommand command, CancellationToken cancellationToken);

    /// <summary>Reads every punch of the clock in Settings now, over the network, and keeps those that aren't here yet.</summary>
    Task<PunchClockFetch> FetchAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPunchClocks"/>
internal sealed class PunchClockDesk(
    ConnectedClocks clocks, IPunchClockReader reader, ISettingsRepository settings, IPunchRepository punches, ICurrentUser current, IChangeFeed changes)
    : IPunchClocks
{
    public Task<PunchClockStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PunchClocks);
        return Task.FromResult(clocks.Status);
    }

    public Task SendAsync(PunchClockCommand command, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.PunchClocks);
        var clock = clocks.Find(command.SerialNumber)
            ?? throw new BusinessRuleException("That punch clock hasn't connected since the server started.");
        switch (command.Action)
        {
            case ClockAction.SendPunches:
                var (from, to) = (command.From ?? new DateOnly(2000, 1, 1), command.To ?? new DateOnly(2099, 12, 31));
                if (to < from)
                {
                    throw new BusinessRuleException("The period ends before it starts.");
                }

                clock.Ask($"DATA QUERY ATTLOG StartTime={from:yyyy-MM-dd} 00:00:00\tEndTime={to:yyyy-MM-dd} 23:59:59");
                clocks.Note(clock.SerialNumber, "Asked to send its punches again.");
                break;
            case ClockAction.StartOver:
                clock.StartOver();
                clock.Ask("CHECK");
                clocks.Note(clock.SerialNumber, "Asked to send everything as if it were new.");
                break;
            case ClockAction.Restart:
                clock.Ask("REBOOT");
                clocks.Note(clock.SerialNumber, "Asked to restart.");
                break;
            default:
                clock.Ask("CHECK");
                clocks.Note(clock.SerialNumber, "Asked to look for something to send.");
                break;
        }

        changes.Published(ChangeArea.PunchClocks, 0);
        return Task.CompletedTask;
    }

    public async Task<PunchClockFetch> FetchAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.PunchClocks);
        var contents = await reader.ReadAsync(await settings.GetPunchClockAsync(cancellationToken), cancellationToken);
        var added = await punches.AddNewAsync(contents.Read.Punches, cancellationToken);
        if (added > 0)
        {
            changes.Published(ChangeArea.Punches, 0);
        }

        return new(contents.Name, contents.SerialNumber, contents.Read.Punches.Count, added, contents.Read.NotANumber);
    }
}
