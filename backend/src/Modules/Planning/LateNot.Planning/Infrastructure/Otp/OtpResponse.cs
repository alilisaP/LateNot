namespace LateNot.Planning.Infrastructure.Otp;

// Wire model of the planConnection response; only the fields PlanArriveBy.graphql selects.
internal sealed record OtpResponse(OtpData? Data, List<OtpError>? Errors);

internal sealed record OtpError(string Message);

internal sealed record OtpData(OtpConnection? PlanConnection);

internal sealed record OtpConnection(List<OtpEdge>? Edges);

internal sealed record OtpEdge(OtpItinerary Node);

internal sealed record OtpItinerary(
    DateTimeOffset Start,
    DateTimeOffset End,
    int WalkTime,
    int WaitingTime,
    int NumberOfTransfers,
    List<OtpLeg> Legs);

internal sealed record OtpLeg(
    string Mode,
    string? Headsign,
    OtpLegTime Start,
    OtpLegTime End,
    OtpPlace From,
    OtpPlace To,
    OtpRoute? Route,
    OtpTrip? Trip,
    OtpGeometry? LegGeometry = null);

internal sealed record OtpLegTime(DateTimeOffset ScheduledTime, OtpEstimate? Estimated);

internal sealed record OtpEstimate(DateTimeOffset? Time);

internal sealed record OtpPlace(string? Name, double Lat, double Lon, OtpStop? Stop);

internal sealed record OtpStop(string GtfsId);

internal sealed record OtpRoute(string? ShortName);

internal sealed record OtpTrip(string GtfsId);

/// <summary>The leg's line as a Google-encoded polyline (precision 5).</summary>
internal sealed record OtpGeometry(string? Points);
