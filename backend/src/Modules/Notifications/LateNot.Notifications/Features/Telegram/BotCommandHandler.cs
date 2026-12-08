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
    NotificationsDbContext db, IScheduleReader schedule, ILeavePlanProvider leavePlans, IClock clock)
{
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
            return "Linked. I'll send your leave-time reminders here. Try /today, /tomorrow, /next or /options.";
        }

        if (link is null || !link.IsAuthorized(chatId)) return null;

        return command switch
        {
            "/start" => "Already linked. Try /today, /tomorrow, /next or /options.",
            "/today" => await TodayAsync(now, ct),
            "/tomorrow" => await TomorrowAsync(now, ct),
            "/next" => await NextAsync(now, ct),
            "/options" => await OptionsAsync(now, ct),
            _ => "Commands: /today, /tomorrow, /next, /options",
        };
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

    private async Task<string> OptionsAsync(Instant now, CancellationToken ct)
    {
        var events = await schedule.GetEventsStartingBetweenAsync(now, now + NextHorizon, ct);
        if (events.Count == 0) return "No events in the next 7 days.";

        try
        {
            var options = await leavePlans.GetOptionsAsync(events[0].Id, events[0].StartUtc, ct);
            return options.Count == 0
                ? $"{events[0].Title}: no route (set a default origin, or no journey arrives in time)."
                : ReminderMessages.FormatOptions(options);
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
