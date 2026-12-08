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

    /// <summary>
    /// The "changed plan" message. <paramref name="info"/> is the new plan (for <see cref="PlanChangeKind.CannotMakeIt"/> the soonest,
    /// late one). Says what changed and why (which vehicle runs late), then the full new route.
    /// </summary>
    public static string FormatChange(PlanChange change, LeaveInfo info, Instant now)
    {
        var zone = ZoneOf(info.TimeZoneId);
        var leaveAt = Time(info.LeaveAt, zone);
        var was = Time(change.Previous.LeaveAt, zone);
        var beThere = $"Be at {info.DestinationName} by {Time(info.ArriveBy, zone)}.";
        var why = DelayReasons(info);

        var lines = new List<string>();
        switch (change.Kind)
        {
            case PlanChangeKind.LeaveTimeMoved:
                var shift = (int)Math.Round((info.LeaveAt - change.Previous.LeaveAt).TotalMinutes);
                lines.Add($"Plan changed: {info.EventTitle}");
                lines.Add($"Leave at {leaveAt} instead of {was} ({Math.Abs(shift)} min {(shift > 0 ? "later" : "earlier")}).");
                if (why is not null) lines.Add(why);
                lines.Add(beThere);
                break;

            case PlanChangeKind.RouteChanged:
                lines.Add($"Plan changed: {info.EventTitle}");
                if (why is not null) lines.Add(why);
                lines.Add($"Take {Vehicles(info)} instead. Leave at {leaveAt} (was {was}).");
                lines.Add(beThere);
                break;

            case PlanChangeKind.CannotMakeIt:
                var late = Math.Max(1, (int)Math.Ceiling((info.ArrivesAt - info.ArriveBy).TotalMinutes));
                lines.Add($"Heads-up: you will be late for {info.EventTitle}");
                lines.Add($"With the current delays the best journey arrives {Time(info.ArrivesAt, zone)}, {late} min after {Time(info.ArriveBy, zone)}.");
                if (why is not null) lines.Add(why);
                lines.Add($"Best option: leave at {leaveAt}.");
                break;

            case PlanChangeKind.BackOnTrack:
                lines.Add($"Back on track: {info.EventTitle}");
                lines.Add($"A journey arrives in time again. Leave at {leaveAt}.");
                lines.Add(beThere);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(change));
        }

        if (info.Chain is { } chain)
            lines.Add($"From {info.OriginName}, after {chain.PreviousTitle} (ends {Time(chain.EndsAt, zone)}).");

        return $"{string.Join('\n', lines)}\n\n{Steps(info, zone)}";
    }

    /// <summary>
    /// Service notices that mention the lines of the planned journey: one bullet per notice with the user's own vehicles
    /// first ("Bus 127"), then the notice's title. Titles only, the full texts are pages long. More than
    /// <paramref name="maxListed"/> are summed up.
    /// </summary>
    public static string FormatAlerts(IReadOnlyList<LateNot.Live.Contracts.LineAlert> alerts, LeaveInfo info, int maxListed)
    {
        var zone = ZoneOf(info.TimeZoneId);
        var label = info.Steps
            .Where(s => !s.IsWalk && s.Line is not null)
            .GroupBy(s => s.Line!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => $"{VehicleName(g.First().Mode)} {g.Key}", StringComparer.OrdinalIgnoreCase);

        var lines = new List<string>
        {
            $"{(alerts.Count == 1 ? "Service notice" : "Service notices")} for your trip: {info.EventTitle} (leave {Time(info.LeaveAt, zone)})",
        };
        foreach (var alert in alerts.Take(maxListed))
            lines.Add($"• {string.Join(", ", alert.Lines.Select(l => label.GetValueOrDefault(l, l)))}: {alert.Header}");
        if (alerts.Count > maxListed) lines.Add($"+{alerts.Count - maxListed} more on your lines.");
        return string.Join('\n', lines);
    }

    /// <summary>
    /// The reply to a shared location: the next event planned from where the user stands. Nothing can start before now, so
    /// "leave now" means the best option still needs you to go straight away.
    /// </summary>
    public static string FormatFromLocation(EventForPlanning evt, PlanStatus status, Instant now)
    {
        var zone = ZoneOf(evt.TimeZoneId);

        if (status.OnTime is { } info)
        {
            var wait = (int)Math.Round((info.LeaveAt - now).TotalMinutes);
            var when = wait <= 0 ? "Leave now." : $"Leave in {wait} min (at {Time(info.LeaveAt, zone)}).";
            var message = $"From your location: {info.EventTitle}\n{when} Be at {info.DestinationName} by {Time(info.ArriveBy, zone)}.\n\n{Steps(info, zone)}";
            return FallbackLine(info, zone) is { } fallback ? $"{message}\n\n{fallback}" : message;
        }

        if (status.Late is { } late)
        {
            var minutes = Math.Max(1, (int)Math.Ceiling((late.ArrivesAt - late.ArriveBy).TotalMinutes));
            return $"From your location you will be late for {late.EventTitle}.\n" +
                   $"The best journey arrives {Time(late.ArrivesAt, zone)}, {minutes} min after {Time(late.ArriveBy, zone)}. Leave now.\n\n{Steps(late, zone)}";
        }

        return $"{evt.Title}: no journey from your location gets you there in time.";
    }

    /// <summary>
    /// The /alerts reply: every service notice on the lines of the next journeys, with its full text (alerts are long; the bot
    /// sends the result in parts). <paramref name="plans"/> only supply the vehicle names ("Bus 181") for the lines.
    /// </summary>
    public static string FormatAlertDetails(IReadOnlyList<LateNot.Live.Contracts.LineAlert> alerts, IReadOnlyList<LeaveInfo> plans, int maxListed)
    {
        var label = plans.SelectMany(p => p.Steps)
            .Where(s => !s.IsWalk && s.Line is not null)
            .GroupBy(s => s.Line!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => $"{VehicleName(g.First().Mode)} {g.Key}", StringComparer.OrdinalIgnoreCase);

        var parts = new List<string>
        {
            $"{(alerts.Count == 1 ? "Service notice" : "Service notices")} on the lines of your next trips ({string.Join(", ", label.Values)}):",
        };
        foreach (var alert in alerts.Take(maxListed))
        {
            var lines = string.Join(", ", alert.Lines.Select(l => label.GetValueOrDefault(l, l)));
            var body = string.IsNullOrWhiteSpace(alert.Description) ? "" : "\n" + Tidy(alert.Description);
            parts.Add($"• {lines}: {alert.Header}{body}");
        }
        if (alerts.Count > maxListed) parts.Add($"+{alerts.Count - maxListed} more notices on your lines.");
        return string.Join("\n\n", parts);
    }

    /// <summary>Alert texts come with Windows line breaks, trailing spaces and runs of blank lines.</summary>
    private static string Tidy(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd());
        var tidy = System.Text.RegularExpressions.Regex.Replace(string.Join('\n', lines), "\n{3,}", "\n\n");
        return tidy.Trim();
    }

    /// <summary>"Tram 17 is running 8 min late." for every ride that is at least a minute behind; null when none is.</summary>
    private static string? DelayReasons(LeaveInfo info)
    {
        var late = info.Steps
            .Where(s => !s.IsWalk && s.Delay >= Duration.FromMinutes(1))
            .Select(s => $"{VehicleName(s.Mode)} {s.Line} is running {(int)Math.Round(s.Delay.TotalMinutes)} min late.")
            .ToList();
        return late.Count == 0 ? null : string.Join(' ', late);
    }

    /// <summary>"Bus 160" or "Tram 17 → Bus 160".</summary>
    private static string Vehicles(LeaveInfo info)
    {
        var rides = info.Steps.Where(s => !s.IsWalk).Select(r => $"{VehicleName(r.Mode)} {r.Line}").ToList();
        return rides.Count == 0 ? "the walk" : string.Join(" → ", rides);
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
            var behind = step.Delay >= Duration.FromMinutes(1) ? $" (+{(int)Math.Round(step.Delay.TotalMinutes)} min late)" : "";
            lines.Add($"• {VehicleName(step.Mode)} {step.Line}{towards}, departs {Time(step.Start, zone)}{behind}");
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
