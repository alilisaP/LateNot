using LateNot.Live.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Planning.Features.Today;

/// <param name="Date">The local (Warsaw) day.</param>
/// <param name="Now">When this was worked out, so the app can say "leave in 23 min" without trusting its own clock.</param>
public sealed record DayResponse(DateOnly Date, string TimeZone, DateTimeOffset Now, IReadOnlyList<DayEventResponse> Events);

/// <param name="State">"upcoming", "inProgress" or "over". Only upcoming events are planned.</param>
/// <param name="Plan">Null for events that are not upcoming, and for upcoming ones past the planning cap.</param>
public sealed record DayEventResponse(
    Guid EventId, string Title, DateTimeOffset Start, DateTimeOffset? End, PlaceResponse Place, string State, DayPlanResponse? Plan);

/// <param name="Status">
/// "onTime" (a journey arrives in time), "delayed" (the same, but a vehicle is running late), "late" (delays make every journey
/// arrive after the deadline), "noRoute" (nothing arrives in time on the timetable), "noOrigin" (no default origin set),
/// "stayPut" (the previous event is at the same place), "unavailable" (the journey planner could not be asked).
/// </param>
/// <param name="DelayMinutes">The largest delay of any ride, 0 when none is late.</param>
/// <param name="LateByMinutes">How long after the deadline the soonest journey arrives; 0 unless the status is "late".</param>
public sealed record DayPlanResponse(
    string Status,
    string OriginName,
    DateTimeOffset? LeaveAt,
    DateTimeOffset? ArriveBy,
    DateTimeOffset? ArrivesAt,
    int DelayMinutes,
    int LateByMinutes,
    int WalkMinutes,
    int Transfers,
    IReadOnlyList<DayRideResponse> Rides,
    ChainResponse? Chain,
    IReadOnlyList<DayAlertResponse> Alerts);

/// <param name="From">The stop to board at.</param>
public sealed record DayRideResponse(string Mode, string? Line, string From, DateTimeOffset Departs, int DelayMinutes);

/// <summary>A service notice on a line of the journey; the full text is behind the bot's /alerts for now.</summary>
public sealed record DayAlertResponse(string Id, string Header, IReadOnlyList<string> Lines);

/// <summary>
/// The day at a glance: each event of the day, and for those still to come, when to leave and what to take.
/// Planning is sequential (the schedule's database connection is not shared between parallel calls) and capped, so a busy day
/// cannot flood OpenTripPlanner.
/// </summary>
internal sealed class DayPlanner(
    IScheduleReader schedule, EventPlanner planner, ILiveAlerts alerts, IClock clock, ILogger<DayPlanner>? logger = null)
{
    public static readonly DateTimeZone Zone = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];

    /// <summary>At most this many upcoming events are planned per request.</summary>
    public const int MaxPlanned = 12;

    public async Task<DayResponse> BuildAsync(LocalDate date, CancellationToken ct = default)
    {
        var now = clock.GetCurrentInstant();
        var from = date.AtStartOfDayInZone(Zone).ToInstant();
        var to = date.PlusDays(1).AtStartOfDayInZone(Zone).ToInstant();

        var events = new List<DayEventResponse>();
        var planned = 0;
        var plannerDown = false;

        foreach (var evt in await schedule.GetEventsStartingBetweenAsync(from, to, ct))
        {
            var eventZone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(evt.TimeZoneId) ?? Zone;
            var state = StateOf(evt, now);

            DayPlanResponse? plan = null;
            if (state == "upcoming" && planned < MaxPlanned)
            {
                planned++;
                // One failed call means OpenTripPlanner is down: do not wait for a timeout once per remaining event.
                plan = plannerDown ? Unavailable() : await PlanAsync(evt, now, eventZone, ct);
                plannerDown |= plan?.Status == "unavailable";
            }

            events.Add(new DayEventResponse(
                evt.Id, evt.Title, Local(evt.StartUtc, eventZone), evt.EndUtc is { } end ? Local(end, eventZone) : null,
                new PlaceResponse(evt.Place.Id, evt.Place.Name), state, plan));
        }

        return new DayResponse(new DateOnly(date.Year, date.Month, date.Day), Zone.Id, now.InZone(Zone).ToDateTimeOffset(), events);
    }

    private static string StateOf(EventForPlanning evt, Instant now)
    {
        if (evt.StartUtc > now) return "upcoming";
        // Without a known end an event that has started counts as over rather than running forever.
        return evt.EndUtc is { } end && end > now ? "inProgress" : "over";
    }

    private async Task<DayPlanResponse?> PlanAsync(EventForPlanning evt, Instant now, DateTimeZone zone, CancellationToken ct)
    {
        PlanOutcome outcome;
        try
        {
            // Nothing can start before now: a trip whose walk should already have begun is no option.
            outcome = await planner.PlanAsync(evt.Id, fromPlaceId: null, evt.StartUtc, notBeforeFloor: now, ct: ct);
        }
        catch (JourneyPlanningException e)
        {
            logger?.LogWarning(e, "Journey planner unavailable while planning the day");
            return Unavailable();
        }

        return outcome switch
        {
            PlanOutcome.NoOrigin => Empty("noOrigin", ""),
            PlanOutcome.Planned { Chain.StayPut: true } p => Empty("stayPut", p.Origin.Name, p),
            PlanOutcome.Planned { Leave: { } leave } p => FromPlan(p, leave, late: false, zone, now),
            PlanOutcome.Planned { Late: { } late } p => FromPlan(p, late, late: true, zone, now),
            PlanOutcome.Planned p => Empty("noRoute", p.Origin.Name, p),
            _ => null, // the event vanished between listing and planning
        };
    }

    private DayPlanResponse FromPlan(PlanOutcome.Planned p, LeavePlan plan, bool late, DateTimeZone zone, Instant now)
    {
        var legs = plan.Itinerary.Legs;
        var rides = legs.Where(l => l.IsTransit)
            .Select(l => new DayRideResponse(l.Mode.ToString(), l.RouteShortName, l.From.Name, Local(l.Start, zone), DelayMinutes(l.Delay)))
            .ToList();

        var lines = rides.Where(r => r.Line is not null).Select(r => r.Line!).Distinct().ToList();
        var notices = lines.Count == 0
            ? []
            : alerts.GetAlertsForLines(lines, plan.LeaveAt, plan.Itinerary.End)
                .Select(a => new DayAlertResponse(a.Id, a.Header, a.Lines)).ToList();

        var delay = rides.Count == 0 ? 0 : rides.Max(r => r.DelayMinutes);
        var status = late ? "late" : delay > 0 ? "delayed" : "onTime";
        var lateBy = late ? Math.Max(1, (int)Math.Ceiling((plan.Itinerary.End - p.ArriveBy).TotalMinutes)) : 0;

        return new DayPlanResponse(
            status, p.Origin.Name, Local(plan.LeaveAt, zone), Local(p.ArriveBy, zone), Local(plan.Itinerary.End, zone),
            delay, lateBy, (int)Math.Round(plan.Itinerary.WalkTime.TotalMinutes), plan.Itinerary.Transfers, rides,
            p.Chain is { } c ? new ChainResponse(c.PreviousTitle, Local(c.EndsAt, zone), c.StayPut) : null, notices);
    }

    private static DayPlanResponse Empty(string status, string originName, PlanOutcome.Planned? p = null) => new(
        status, originName, null, null, null, 0, 0, 0, 0, [],
        p?.Chain is { } c ? new ChainResponse(c.PreviousTitle, c.EndsAt.InUtc().ToDateTimeOffset(), c.StayPut) : null, []);

    private static DayPlanResponse Unavailable() => Empty("unavailable", "");

    /// <summary>Whole minutes of lateness, counting anything under a minute as on time (the estimates are not that exact).</summary>
    private static int DelayMinutes(Duration d) => d >= Duration.FromMinutes(1) ? (int)Math.Round(d.TotalMinutes) : 0;

    private static DateTimeOffset Local(Instant instant, DateTimeZone zone) => instant.InZone(zone).ToDateTimeOffset();
}
