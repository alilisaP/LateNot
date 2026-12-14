using NodaTime;

namespace LateNot.Live.Contracts;

/// <summary>What live data says about the vehicle running a trip.</summary>
public interface ILiveDelays
{
    /// <summary>How late the vehicle on a trip is now, or null when nothing reliable is known. In memory and cheap; accepts OTP's prefixed ids.</summary>
    TripDelay? GetDelay(string tripId);
}

/// <param name="Delay">Positive = late, negative = early.</param>
/// <param name="NotStarted">Still waiting at the first stop, so Delay is zero.</param>
public sealed record TripDelay(Duration Delay, bool NotStarted, Duration ReportAge);
