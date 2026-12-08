using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Notifications.Domain;

/// <summary>
/// Plain-text wording of reminders and schedule summaries. Every message is a headline, then one line per step:
/// <code>
/// Leave now: Lesson
/// Be at School by 18:30.
///
/// • Walk 9 min to Stawki
/// • Tram 33 towards Kielecka, departs 18:13
/// • Arrive 18:27
/// </code>
/// Times are shown in the event's own zone.
/// </summary>
public static class ReminderMessages
{
    private static readonly LocalTimePattern Hhmm = LocalTimePattern.CreateWithInvariantCulture("HH:mm");

    /// <param name="now">Used to say how many minutes remain in the "leaving soon" reminder.</param>
    public static string Format(ReminderStage stage, LeaveInfo info, Instant now)
    {
        var zone = ZoneOf(info.TimeZoneId);
        var leaveAt = Time(info.LeaveAt, zone);
        var beThere = $"Be at {info.DestinationName} by {Time(info.ArriveBy, zone)}.";

        var headline = stage switch
        {
            ReminderStage.EveningBefore =>
                $"Tomorrow: {info.EventTitle}\n{beThere} Leave from {info.OriginName} at {leaveAt}.",
            ReminderStage.LeavingSoon =>
                $"Leave in {Math.Max(0, (int)Math.Round((info.LeaveAt - now).TotalMinutes))} min (at {leaveAt}): {info.EventTitle}\n{beThere}",
            ReminderStage.LeaveNow =>
                $"Leave now: {info.EventTitle}\n{beThere}",
            ReminderStage.GetReady =>
                $"Start getting ready: {info.EventTitle} is at {Time(info.EventStart, zone)}.\n" +
                $"Leave from {info.OriginName} at {leaveAt} ({InTime(info.LeaveAt - now)}).",
            _ => throw new ArgumentOutOfRangeException(nameof(stage)),
        };

        // The nudge to get ready is deliberately short; the full route follows in the later reminders.
        if (stage == ReminderStage.GetReady) return headline;

        if (info.Chain is { } chain)
            headline += $"\nFrom {info.OriginName}, after {chain.PreviousTitle} (ends {Time(chain.EndsAt, zone)}).";

        var message = $"{headline}\n\n{Steps(info, zone)}";

        // The fallback only helps once departure is near; the evening before it would just go stale.
        if (stage is ReminderStage.LeavingSoon or ReminderStage.LeaveNow && FallbackLine(info, zone) is { } fallback)
            message += $"\n\n{fallback}";
        return message;
    }

    /// <summary>The ranked journeys for one event (as returned by the planner, recommended first), for the /options command.</summary>
    public static string FormatOptions(IReadOnlyList<LeaveInfo> options)
    {
        if (options.Count == 0) return "No journey arrives in time.";

        var first = options[0];
        var zone = ZoneOf(first.TimeZoneId);
        var lines = new List<string> { $"Options for {first.EventTitle} (be at {first.DestinationName} by {Time(first.ArriveBy, zone)}):" };

        for (var i = 0; i < options.Count; i++)
        {
            var o = options[i];
            var recommended = i == 0 ? " (recommended)" : "";
            lines.Add("");
            lines.Add($"{i + 1}. Leave {Time(o.LeaveAt, zone)}, arrive {Time(o.ArrivesAt, zone)}{recommended}");
            lines.Add($"   {OptionSummary(o)}");
        }

        return string.Join('\n', lines);
    }

    private static string OptionSummary(LeaveInfo info)
    {
        var rides = info.Steps.Where(s => !s.IsWalk).ToList();
        var walkMinutes = (int)Math.Round(info.Steps.Where(s => s.IsWalk).Sum(s => (s.End - s.Start).TotalMinutes));
        var walking = walkMinutes > 0 ? $" · walk {walkMinutes} min" : "";

        if (rides.Count == 0) return $"Walk only{walking}";

        var vehicles = string.Join(" → ", rides.Select(r => $"{VehicleName(r.Mode)} {r.Line}"));
        var transfers = rides.Count - 1;
        var transferText = transfers switch { 0 => "direct", 1 => "1 transfer", _ => $"{transfers} transfers" };
        return $"{vehicles} · {transferText}{walking}";
    }

    private static string? FallbackLine(LeaveInfo info, DateTimeZone zone)
    {
        if (info.Fallback is not { } fallback) return null;

        var ride = fallback.FirstRide;
        var plannedStop = info.Steps.FirstOrDefault(s => !s.IsWalk)?.From;
        var from = ride.From == plannedStop ? "" : $" from {ride.From}";

        var late = fallback.ArrivesAt - info.ArriveBy;
        var outcome = late > Duration.Zero
            ? $"{(int)Math.Ceiling(late.TotalMinutes)} min late"
            : "still on time";

        return $"If you miss it: {VehicleName(ride.Mode)} {ride.Line}{from} at {Time(ride.Start, zone)}, " +
               $"arrive {Time(fallback.ArrivesAt, zone)} ({outcome})";
    }

    /// <summary>The entry for /today and /next: the event, when to leave, and the steps.</summary>
    public static string FormatEventLine(EventForPlanning evt, LeaveInfo? info, string? planNote = null)
    {
        var zone = ZoneOf(evt.TimeZoneId);
        var headline = $"{Time(evt.StartUtc, zone)} {evt.Title}\nat {evt.Place.Name}";

        if (info is not null)
        {
            var chained = info.Chain is { } c ? $"\nFrom {info.OriginName}, after {c.PreviousTitle} (ends {Time(c.EndsAt, zone)})" : "";
            return $"{headline}\nLeave at {Time(info.LeaveAt, zone)}{chained}\n\n{Steps(info, zone)}";
        }
        return planNote is null ? headline : $"{headline}\n{planNote}";
    }

    private static string Steps(LeaveInfo info, DateTimeZone zone)
    {
        var lines = new List<string>();
        foreach (var step in info.Steps)
        {
            if (step.IsWalk)
            {
                var minutes = Math.Max(1, (int)Math.Round((step.End - step.Start).TotalMinutes));
                lines.Add($"• Walk {minutes} min to {step.To}");
                continue;
            }

            var towards = step.Headsign is null ? "" : $" towards {step.Headsign}";
            lines.Add($"• {VehicleName(step.Mode)} {step.Line}{towards}, departs {Time(step.Start, zone)}");
            lines.Add($"• Get off at {step.To} ({Time(step.End, zone)})");
        }

        lines.Add($"• Arrive {Time(info.ArrivesAt, zone)}");
        return string.Join('\n', lines);
    }

    private static string VehicleName(string? mode) => mode switch
    {
        "Subway" => "Metro",
        "Rail" => "Train",
        null or "" or "Other" => "Take",
        _ => mode, // Tram, Bus
    };

    /// <summary>"in 51 min", "in 1 h 28 min", or "now" once the time has come.</summary>
    private static string InTime(Duration remaining)
    {
        var minutes = (int)Math.Round(remaining.TotalMinutes);
        if (minutes <= 0) return "now";
        return minutes < 60 ? $"in {minutes} min" : $"in {minutes / 60} h {minutes % 60} min";
    }

    private static string Time(Instant instant, DateTimeZone zone) => Hhmm.Format(instant.InZone(zone).TimeOfDay);

    private static DateTimeZone ZoneOf(string id) => DateTimeZoneProviders.Tzdb.GetZoneOrNull(id) ?? DateTimeZone.Utc;
}
