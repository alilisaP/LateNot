using LateNot.Schedule.Domain;
using NodaTime;

namespace LateNot.Schedule.Features;

public sealed record EventResponse(
    Guid Id,
    string Title,
    Guid PlaceId,
    string PlaceName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string TimeZoneId,
    int ArriveEarlyMinutes,
    string? Notes,
    string? RecurrenceRule = null,
    Guid? SourceId = null)
{
    internal static EventResponse From(Event e) => new(
        e.Id, e.Title, e.PlaceId, e.Place.Name,
        e.StartUtc.ToDateTimeOffset(), e.EndUtc.ToDateTimeOffset(),
        e.TimeZoneId, e.ArriveEarlyMinutes, e.Notes, e.RecurrenceRule, e.SourceId);

    internal static EventResponse From(EventWithPlace e) => new(
        e.Event.Id, e.Event.Title, e.Event.PlaceId, e.Place.Name,
        e.Event.StartUtc.ToDateTimeOffset(), e.Event.EndUtc.ToDateTimeOffset(),
        e.Event.TimeZoneId, e.Event.ArriveEarlyMinutes, e.Event.Notes, e.Event.RecurrenceRule, e.Event.SourceId);

    /// <summary>One occurrence: its times replace the first occurrence's.</summary>
    internal static EventResponse From(Event e, Occurrence o) =>
        From(e) with { StartUtc = o.Start.ToDateTimeOffset(), EndUtc = o.End.ToDateTimeOffset() };
}

internal sealed record EventWithPlace(Event Event, Place Place);
