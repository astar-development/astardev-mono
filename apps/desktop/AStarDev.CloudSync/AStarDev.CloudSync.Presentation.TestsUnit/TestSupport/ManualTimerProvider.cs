namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class ManualTimerProvider : TimeProvider
{
    private readonly List<ManualTimer> timers = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(callback, state, dueTime);
        timers.Add(timer);

        return timer;
    }

    public void FireDue()
    {
        foreach (var timer in timers.Where(timer => timer.IsDue).ToList()) timer.Fire();
    }

    private sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        private TimeSpan due = dueTime;

        public bool IsDue => due != Timeout.InfiniteTimeSpan;

        public void Fire()
        {
            due = Timeout.InfiniteTimeSpan;
            callback(state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            due = dueTime;

            return true;
        }

        public void Dispose() => due = Timeout.InfiniteTimeSpan;

        public ValueTask DisposeAsync()
        {
            Dispose();

            return ValueTask.CompletedTask;
        }
    }
}
