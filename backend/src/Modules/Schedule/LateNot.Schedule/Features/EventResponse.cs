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
    /// <summary>The event's <see cref="Event.Place"/> must be loaded.</summary>
    internal static EventResponse From(Event e) => new(
        e.Id, e.Title, e.PlaceId, e.Place.Name,
        e.StartUtc.ToDateTimeOffset(), e.EndUtc.ToDateTimeOffset(),
        e.TimeZoneId, e.ArriveEarlyMinutes, e.Notes, e.RecurrenceRule, e.SourceId);

    /// <summary>For an event whose place was just looked up, so it need not be loaded through the navigation property.</summary>
    internal static EventResponse From(EventWithPlace e) => new(
        e.Event.Id, e.Event.Title, e.Event.PlaceId, e.Place.Name,
        e.Event.StartUtc.ToDateTimeOffset(), e.Event.EndUtc.ToDateTimeOffset(),
        e.Event.TimeZoneId, e.Event.ArriveEarlyMinutes, e.Event.Notes, e.Event.RecurrenceRule, e.Event.SourceId);

    /// <summary>One occurrence of the event: its times replace the event's first-occurrence times.</summary>
    internal static EventResponse From(Event e, Occurrence o) =>
        From(e) with { StartUtc = o.Start.ToDateTimeOffset(), EndUtc = o.End.ToDateTimeOffset() };
}

/// <summary>An event with its place, for when only the place just looked up is at hand.</summary>
internal sealed record EventWithPlace(Event Event, Place Place);
