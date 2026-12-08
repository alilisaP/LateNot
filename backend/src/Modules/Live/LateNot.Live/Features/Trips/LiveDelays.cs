using LateNot.Live.Contracts;

namespace LateNot.Live.Features.Trips;

/// <summary>Implements the Live contract on top of <see cref="TripTracker"/>.</summary>
internal sealed class LiveDelays(TripTracker tracker) : ILiveDelays
{
    public TripDelay? GetDelay(string tripId)
    {
        if (tracker.Find(tripId) is not { Delay: { } delay } info) return null;
        return new TripDelay(delay, info.State == DelayState.NotStarted, info.ReportAge);
    }
}
