using NodaTime;

namespace LateNot.Live.Contracts;

/// <summary>What the live data says about the vehicle currently running a trip, as other modules (planning) need to know it.</summary>
public interface ILiveDelays
{
    /// <summary>
    /// How late the vehicle running <paramref name="tripId"/> is right now, or null when nothing reliable is known
    /// (no vehicle reports that trip, it is not on its route, or the timetable is not loaded). Accepts OpenTripPlanner's
    /// feed-prefixed ids. In memory and cheap: safe to call for every leg of every itinerary.
    /// </summary>
    TripDelay? GetDelay(string tripId);
}

/// <param name="Delay">Positive = late, negative = early.</param>
/// <param name="NotStarted">The vehicle is still waiting at its first stop, so <paramref name="Delay"/> is zero by definition.</param>
/// <param name="ReportAge">How old the vehicle's last position is; an old report says little about the present.</param>
public sealed record TripDelay(Duration Delay, bool NotStarted, Duration ReportAge);
