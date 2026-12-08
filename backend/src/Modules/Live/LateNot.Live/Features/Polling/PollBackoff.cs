namespace LateNot.Live.Features.Polling;

public static class PollBackoff
{
    /// <summary>How long to wait before the next poll: the normal interval, doubled for each failure in a row, but never more than two minutes.</summary>
    public static TimeSpan Delay(TimeSpan interval, int consecutiveFailures)
    {
        var factor = 1 << Math.Clamp(consecutiveFailures, 0, 3);
        var cap = TimeSpan.FromTicks(Math.Max(interval.Ticks, TimeSpan.FromMinutes(2).Ticks));
        var delay = interval * factor;
        return delay > cap ? cap : delay;
    }
}
