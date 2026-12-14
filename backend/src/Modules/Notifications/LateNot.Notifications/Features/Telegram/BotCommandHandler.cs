using LateNot.Live.Contracts;
using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>
/// Decides the reply to one incoming bot message. Only the linked chat is ever answered; the single exception is a
/// successful <c>/start &lt;code&gt;</c>. Everyone else gets silence, so the bot reveals nothing to strangers.
/// </summary>
internal sealed class BotCommandHandler(
    NotificationsDbContext db, IScheduleReader schedule, ILeavePlanProvider leavePlans, ILiveAlerts liveAlerts, IClock clock)
{
    private const string CommandList = "Commands: /today, /tomorrow, /next, /options, /alerts, /here";

    /// <summary>
    /// The reply to <c>/here</c>. The bot service recognises it and attaches a "share my location" button; the user then taps it
    /// and the location arrives as a message (see <see cref="HandleLocationAsync"/>).
    /// </summary>
    public const string ShareLocationPrompt =
        "Tap the button below to share your location and I'll plan your next trip from where you are. " +
        "(Your location is only used for that plan and is not stored.)";

    /// <summary>How many journeys /alerts looks at, and how many notices it prints.</summary>
    private const int AlertEvents = 5, AlertsListed = 8;
    private static readonly Duration AlertHorizon = Duration.FromHours(36);

    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly Duration NextHorizon = Duration.FromDays(7);

    /// <returns>The reply text, or null when the message must be ignored.</returns>
    public async Task<string?> HandleAsync(long chatId, string? text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = parts[0].Split('@')[0].ToLowerInvariant(); // "/today@MyBot" in group chats
        var argument = parts.Length > 1 ? parts[1] : null;

        var link = await db.TelegramLinks.SingleOrDefaultAsync(ct);
        var now = clock.GetCurrentInstant();

        if (command == "/start" && link is not null && link.TryComplete(argument, chatId, now))
        {
            await db.SaveChangesAsync(ct);
            return "Linked. I'll send your leave-time reminders here. Try /today, /tomorrow, /next, /options, /alerts or /here.";
        }

        if (link is null || !link.IsAuthorized(chatId)) return null;

        return command switch
        {
            "/start" => "Already linked. Try /today, /tomorrow, /next, /options, /alerts or /here.",
            "/today" => await TodayAsync(now, ct),
            "/tomorrow" => await TomorrowAsync(now, ct),
            "/next" => await NextAsync(now, ct),
            "/options" => await OptionsAsync(now, ct),
            "/alerts" => await AlertsAsync(now, ct),
            "/here" => ShareLocationPrompt,
            _ => CommandList,
        };
    }

    /// <summary>
    /// The user shared their location: plan the next event from there. Like text messages, only the linked chat is answered.
    /// The coordinates are used for this one plan and are neither stored nor logged.
    /// </summary>
    /// <returns>The reply text, or null when the message must be ignored.</returns>
    public async Task<string?> HandleLocationAsync(long chatId, double latitude, double longitude, CancellationToken ct = default)
    {
        var link = await db.TelegramLinks.SingleOrDefaultAsync(ct);
        if (link is null || !link.IsAuthorized(chatId)) return null;

        var now = clock.GetCurrentInstant();
        var events = await schedule.GetEventsStartingBetweenAsync(now, now + NextHorizon, ct);
        if (events.Count == 0) return "No events in the next 7 days to plan for.";

        try
        {
            var status = await leavePlans.GetPlanStatusFromAsync(events[0].Id, events[0].StartUtc, latitude, longitude, ct);
            return ReminderMessages.FormatFromLocation(events[0], status, now);
        }
        catch (LeavePlanUnavailableException)
        {
            return "Route planner unavailable right now.";
        }
    }

    /// <summary>Every service notice on the lines of the next journeys, with the full text (unlike the short heads-up that is sent on its own).</summary>
    private async Task<string> AlertsAsync(Instant now, CancellationToken ct)
    {
        var events = await schedule.GetEventsStartingBetweenAsync(now, now + AlertHorizon, ct);
        if (events.Count == 0) return "No events in the next 36 hours, so no journeys to check.";

        var plans = new List<LeaveInfo>();
        try
        {
            foreach (var evt in events.Take(AlertEvents))
            {
                var status = await leavePlans.GetPlanStatusAsync(evt.Id, evt.StartUtc, ct);
                if ((status.OnTime ?? status.Late) is { } plan) plans.Add(plan);
            }
        }
        catch (LeavePlanUnavailableException)
        {
            return "Route planner unavailable right now.";
        }

        if (plans.Count == 0) return "No journeys planned for your next events (is a default origin set?), so there is nothing to check.";

        var lines = plans.SelectMany(p => p.Steps).Where(s => !s.IsWalk && s.Line is not null).Select(s => s.Line!).Distinct().ToList();
        if (lines.Count == 0) return "Your next journeys are walks only, so no service notices apply.";

        var alerts = liveAlerts.GetAlertsForLines(lines, plans.Min(p => p.LeaveAt), plans.Max(p => p.ArrivesAt));
        return alerts.Count == 0
            ? $"No service notices on {string.Join(", ", lines)} for your next trips."
            : ReminderMessages.FormatAlertDetails(alerts, plans, AlertsListed);
    }

    private async Task<string> TodayAsync(Instant now, CancellationToken ct)
    {
        var endOfToday = StartOfDay(now, daysAhead: 1);
        return await DayAsync(now, endOfToday, "Nothing left today.", ct);
    }

    private async Task<string> TomorrowAsync(Instant now, CancellationToken ct)
        => await DayAsync(StartOfDay(now, daysAhead: 1), StartOfDay(now, daysAhead: 2), "Nothing planned for tomorrow.", ct);

    /// <summary>Midnight (Warsaw) at the start of today + <paramref name="daysAhead"/> days.</summary>
    private static Instant StartOfDay(Instant now, int daysAhead)
        => now.InZone(Warsaw).Date.PlusDays(daysAhead).AtStartOfDayInZone(Warsaw).ToInstant();

    private async Task<string> DayAsync(Instant from, Instant to, string emptyMessage, CancellationToken ct)
    {
        var events = await schedule.GetEventsStartingBetweenAsync(from, to, ct);
        if (events.Count == 0) return emptyMessage;

        var lines = new List<string>();
        foreach (var evt in events) lines.Add(await LineAsync(evt, ct));
        return string.Join("\n\n", lines);
    }

    private async Task<string> NextAsync(Instant now, CancellationToken ct)
    {
        var events = await schedule.GetEventsStartingBetweenAsync(now, now + NextHorizon, ct);
        return events.Count == 0 ? "No events in the next 7 days." : await LineAsync(events[0], ct);
    }

    /// <summary>The planner offers up to ten journeys; a chat message lists the best few.</summary>
    private const int MaxOptionsShown = 5;

    private async Task<string> OptionsAsync(Instant now, CancellationToken ct)
    {
        var events = await schedule.GetEventsStartingBetweenAsync(now, now + NextHorizon, ct);
        if (events.Count == 0) return "No events in the next 7 days.";

        try
        {
            var options = await leavePlans.GetOptionsAsync(events[0].Id, events[0].StartUtc, ct);
            return options.Count == 0
                ? $"{events[0].Title}: no route (set a default origin, or no journey arrives in time)."
                : ReminderMessages.FormatOptions(options.Take(MaxOptionsShown).ToList());
        }
        catch (LeavePlanUnavailableException)
        {
            return "Route planner unavailable right now.";
        }
    }

    private async Task<string> LineAsync(EventForPlanning evt, CancellationToken ct)
    {
        try
        {
            var info = await leavePlans.GetLeaveInfoAsync(evt.Id, evt.StartUtc, ct);
            return ReminderMessages.FormatEventLine(evt, info,
                info is null ? "no route (set a default origin, or no journey arrives in time)" : null);
        }
        catch (LeavePlanUnavailableException)
        {
            return ReminderMessages.FormatEventLine(evt, null, "route planner unavailable right now");
        }
    }
}
