using AwesomeAssertions;
using ScheduleApp.Components.Shared;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Components.Tests.Shared;

/// <summary>A page left open overnight loads once as the day has changed, so its new form isn't dated yesterday.</summary>
public class DayReloadsTests
{
    [Test]
    public void A_page_loads_once_the_day_has_changed_and_not_before()
    {
        var (clock, loads) = (new Clock { Now = new DateTime(2026, 12, 26, 23, 58, 30) }, 0);
        using var watch = new DayReloads(clock).Watch(new Page(ChangeArea.Employees), () => loads++);

        clock.Look(new DateTime(2026, 12, 26, 23, 59, 30));
        loads.Should().Be(0);

        clock.Look(new DateTime(2026, 12, 27, 0, 0, 30));
        clock.Look(new DateTime(2026, 12, 27, 0, 1, 30));
        loads.Should().Be(1);

        clock.Look(new DateTime(2026, 12, 30, 8, 0, 0));
        loads.Should().Be(2, "the PC was asleep");
    }

    [Test]
    public void A_page_that_shows_nothing_of_other_PCs_is_left_alone()
    {
        var clock = new Clock();

        using var none = new DayReloads(clock).Watch(new Page(), () => { });
        using var other = new DayReloads(clock).Watch(new object(), () => { });

        clock.IsLooking.Should().BeFalse();
    }

    private sealed class Page(params ChangeArea[] areas) : IReloadsOnChanges
    {
        public IReadOnlyCollection<ChangeArea> ReloadsOn => areas;
    }

    /// <summary>A clock whose one timer goes off as the test says what time it is.</summary>
    private sealed class Clock : TimeProvider, ITimer
    {
        private Action _ring = () => { };

        public DateTime Now { get; set; }

        public bool IsLooking { get; private set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(Now, TimeSpan.Zero);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            (dueTime, period).Should().Be((DayReloads.LookEvery, DayReloads.LookEvery));
            (_ring, IsLooking) = (() => callback(state), true);
            return this;
        }

        public void Look(DateTime now)
        {
            Now = now;
            _ring();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => IsLooking = false;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
