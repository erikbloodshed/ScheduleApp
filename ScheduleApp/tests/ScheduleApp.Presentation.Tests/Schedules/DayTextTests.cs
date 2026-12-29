using System.Globalization;
using AwesomeAssertions;
using ScheduleApp.Domain.Enums;
using ScheduleApp.Presentation.Schedules;
using ScheduleApp.UseCases.Schedules;

namespace ScheduleApp.Presentation.Tests.Schedules;

/// <summary>DayText: a day in a few words, and what a cell says under its type's name.</summary>
public class DayTextTests
{
    public static IEnumerable<Func<(DayShape Shape, string Text, string? Details)>> Days()
    {
        yield return () => (new() { TimeIn = new(5, 0), WorkTimeHours = 10m }, "5:00 AM-3:00 PM", "5:00 AM-3:00 PM");
        yield return () => (new() { TimeIn = new(20, 0), WorkTimeHours = 9m }, "8:00 PM-5:00 AM (+1)", "8:00 PM-5:00 AM (+1)");
        yield return () => (new() { ScheduleType = ScheduleType.Leave, IsPaidLeave = true }, "Leave", "Paid");
        yield return () => (new() { ScheduleType = ScheduleType.Leave, IsPaidLeave = false }, "Unpaid Leave", "Unpaid");
        yield return () => (new() { ScheduleType = ScheduleType.RestDay }, "Rest Day", null);
        yield return () => (new() { ScheduleType = ScheduleType.Flexible, WorkTimeHours = 8m, RestrictedTimeIn = new(5, 0), RestrictedTimeOut = new(21, 0) }, "Flexible (8h, 5:00 AM-9:00 PM)", "8h, 5:00 AM-9:00 PM");
        yield return () => (new() { ScheduleType = ScheduleType.SplitShift, WorkTimeHours = 8m, Windows = [new(new(5, 0), new(9, 0)), new(new(13, 0), new(17, 0))] },
            "Split Shift (8h, 5:00 AM-9:00 AM + 1:00 PM-5:00 PM)", "8h, 5:00 AM-9:00 AM + 1:00 PM-5:00 PM");
    }

    [Test]
    [MethodDataSource(nameof(Days))]
    public void A_day_is_told_in_a_few_words(DayShape shape, string text, string? details)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        (DayText.Of(shape), DayText.DetailsOf(shape)).Should().Be((text, details));
    }

    [Test]
    public void Days_alike_share_a_key_and_one_with_another_window_doesnt()
    {
        DayShape Split(int end) => new() { ScheduleType = ScheduleType.SplitShift, Windows = [new(new(5, 0), new(end, 0))] };

        DayText.KeyOf(Split(9)).Should().Be(DayText.KeyOf(Split(9)));
        DayText.KeyOf(Split(9)).Should().NotBe(DayText.KeyOf(Split(10)));
    }
}
