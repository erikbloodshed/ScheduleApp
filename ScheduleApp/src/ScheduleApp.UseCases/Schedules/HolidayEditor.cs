using System.Globalization;
using ScheduleApp.ApplicationCore.Interfaces;
using ScheduleApp.ApplicationCore.Rules;
using ScheduleApp.Domain.Entities;
using ScheduleApp.Domain.Enums;
using ScheduleApp.UseCases.Accounts;
using ScheduleApp.UseCases.Changes;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace ScheduleApp.UseCases.Schedules;

/// <summary>The company's holidays: anyone signed in sees them, and who may change the schedule changes them.</summary>
public interface IHolidayEditor
{
    /// <summary>By date.</summary>
    Task<IReadOnlyList<HolidayDetail>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds or saves a holiday; its id.</summary>
    Task<int> SaveAsync(HolidayDetail holiday, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IHolidayEditor"/>
internal sealed class HolidayEditor(IUnitOfWork unitOfWork, IHolidayRepository holidays, ICurrentUser current, IChangeFeed changes) : IHolidayEditor
{
    public async Task<IReadOnlyList<HolidayDetail>> ListAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        return [.. (await holidays.ListAsync(cancellationToken)).Select(h => new HolidayDetail(h.Id, h.Date, h.Name, h.Kind))];
    }

    public async Task<int> SaveAsync(HolidayDetail holiday, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Schedule);
        var name = TextRules.Required(holiday.Name, Holiday.NameMaxLength, "the holiday's name");
        if (holiday.Date == default)
        {
            throw new BusinessRuleException("Give the holiday a date.");
        }

        var id = await unitOfWork.RunAsync(
            async () =>
            {
                if (await holidays.FindByDateAsync(holiday.Date, cancellationToken) is { } listed && listed.Id != holiday.Id)
                {
                    throw new BusinessRuleException(
                        $"{holiday.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)} is already listed, as {listed.Name}.");
                }

                var saved = await holidays.SaveAsync(new Holiday { Id = holiday.Id, Date = holiday.Date, Name = name, Kind = holiday.Kind }, cancellationToken);
                return saved != 0 ? saved : throw new BusinessRuleException("That holiday isn't there any more. It may have been deleted on another PC.");
            },
            cancellationToken);
        changes.Published(ChangeArea.Holidays, id);
        return id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Schedule);
        await holidays.DeleteAsync(id, cancellationToken);
        changes.Published(ChangeArea.Holidays, id);
    }
}
