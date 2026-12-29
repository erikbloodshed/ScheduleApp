using AwesomeAssertions;
using ScheduleApp.Components.Shared;
using ScheduleApp.UseCases.Changes;

namespace ScheduleApp.Components.Tests.Shared;

/// <summary>A page loads once for all that one save changed (docs/adr/0005), and misses nothing that comes after.</summary>
public class ChangeReloadsTests
{
    [Test]
    public void A_save_that_touches_20_employees_loads_the_page_once()
    {
        var (notices, clock, loads) = (new Notices(), new Clock(), 0);
        using var watch = new ChangeReloads(notices, clock).Watch(new Page(ChangeArea.Schedule, ChangeArea.Employees), () => loads++);

        notices.Change(ChangeArea.PunchClocks, 1);
        loads.Should().Be(0);
        clock.IsWaiting.Should().BeFalse("the page doesn't show that");
        notices.Change(ChangeArea.Schedule, 0);
        for (var employee = 1; employee <= 20; employee++)
        {
            notices.Change(ChangeArea.Employees, employee);
        }

        loads.Should().Be(0);
        clock.Ring();
        loads.Should().Be(1);
        clock.IsWaiting.Should().BeFalse();

        notices.Change(ChangeArea.Employees, 3);
        clock.Ring();
        loads.Should().Be(2, "a change after the load is another");
    }

    [Test]
    public void The_line_back_loads_the_page_and_a_change_as_it_loads_loads_it_again()
    {
        var (notices, clock, loads) = (new Notices(), new Clock(), 0);
        using var watch = new ChangeReloads(notices, clock).Watch(new Page(ChangeArea.Employees), () =>
        {
            if (++loads == 1)
            {
                notices.Change(ChangeArea.Employees, 1);
            }
        });

        notices.ComeBack();
        clock.Ring();
        loads.Should().Be(1);
        clock.Ring();
        loads.Should().Be(2);
    }

    [Test]
    public void A_page_left_loads_no_more()
    {
        var (notices, clock, loads) = (new Notices(), new Clock(), 0);
        var watch = new ChangeReloads(notices, clock).Watch(new Page(ChangeArea.Employees), () => loads++);
        notices.Change(ChangeArea.Employees, 1);

        watch.Dispose();
        notices.Change(ChangeArea.Employees, 2);
        notices.ComeBack();

        clock.IsWaiting.Should().BeFalse();
        loads.Should().Be(0);
    }

    private sealed class Page(params ChangeArea[] areas) : IReloadsOnChanges
    {
        public IReadOnlyCollection<ChangeArea> ReloadsOn => areas;
    }

    private sealed class Notices : IChangeNotices
    {
        public event Action<ChangeArea, long>? Changed;

        public event Action? Reconnected;

        public void Change(ChangeArea area, long id) => Changed?.Invoke(area, id);

        public void ComeBack() => Reconnected?.Invoke();
    }

    /// <summary>A clock whose one timer goes off when the test says.</summary>
    private sealed class Clock : TimeProvider, ITimer
    {
        private Action _ring = () => { };

        public bool IsWaiting { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _ring = () => callback(state);
            return this;
        }

        public void Ring()
        {
            IsWaiting.Should().BeTrue();
            IsWaiting = false;
            _ring();
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            dueTime.Should().Be(ChangeReloads.Gathering);
            IsWaiting = true;
            return true;
        }

        public void Dispose() => IsWaiting = false;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
