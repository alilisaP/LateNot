using LateNot.Live.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Planning.Features.Today;

public sealed record DayResponse(DateOnly Date, string TimeZone, DateTimeOffset Now, IReadOnlyList<DayEventResponse> Events);

/// <param name="State">"upcoming", "inProgress" or "over"; only upcoming events are planned.</param>
public sealed record DayEventResponse(
    Guid EventId, string Title, DateTimeOffset Start, DateTimeOffset? End, PlaceResponse Place, string State, DayPlanResponse? Plan);

/// <param name="Status">"onTime", "delayed", "late", "noRoute", "noOrigin", "stayPut" or "unavailable".</param>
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

public sealed record DayRideResponse(string Mode, string? Line, string From, DateTimeOffset Departs, int DelayMinutes);

/// <summary>A service notice on a line of the journey.</summary>
public sealed record DayAlertResponse(string Id, string Header, IReadOnlyList<string> Lines);

/// <summary>The day at a glance: each event and, for upcoming ones, when to leave. Planned sequentially and capped.</summary>
internal sealed class DayPlanner(
    IScheduleReader schedule, EventPlanner planner, ILiveAlerts alerts, IClock clock, ILogger<DayPlanner>? logger = null)
{
    public static readonly DateTimeZone Zone = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];

    /// <summary>Upcoming events planned per request.</summary>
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
                // OpenTripPlanner is down: skip the rest instead of timing out per event.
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
        // An event without a known end counts as over once it has started.
        return evt.EndUtc is { } end && end > now ? "inProgress" : "over";
    }

    private async Task<DayPlanResponse?> PlanAsync(EventForPlanning evt, Instant now, DateTimeZone zone, CancellationToken ct)
    {
        PlanOutcome outcome;
        try
        {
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

    /// <summary>Whole minutes late; under a minute counts as on time.</summary>
    private static int DelayMinutes(Duration d) => d >= Duration.FromMinutes(1) ? (int)Math.Round(d.TotalMinutes) : 0;

    private static DateTimeOffset Local(Instant instant, DateTimeZone zone) => instant.InZone(zone).ToDateTimeOffset();
}
