using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Trips;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using NodaTime;

namespace LateNot.Live.Features.Status;

/// <summary>The credit the City Hall requires for its vehicle positions: its name, the download date (the feed's timestamp) and a link.</summary>
public static class Attribution
{
    public static string ForPositions(Instant feedTime) => feedTime.ToUnixTimeSeconds() == 0
        ? "Pozycje pojazdów: Miasto Stołeczne Warszawa, http://api.um.warszawa.pl"
        : $"Pozycje pojazdów: Miasto Stołeczne Warszawa, pobrano {feedTime:uuuu-MM-dd HH:mm} UTC, http://api.um.warszawa.pl";
}

public sealed record FeedHealthResponse(Instant? LastSuccess, Instant? LastAttempt, int? AgeSeconds, string? LastError, int ConsecutiveFailures);

public sealed record CleaningResponse(int Received, int Accepted, IReadOnlyDictionary<string, int> Rejected);

public sealed record ScheduleStatusResponse(bool Loaded, int Trips, IReadOnlyList<string> Dates, Instant? LoadedAt, string? LastError);

public sealed record LiveStatusResponse(
    int Vehicles,
    Instant? PositionsFeedTime,
    FeedHealthResponse PositionsHealth,
    CleaningResponse? LastCleaning,
    int Alerts,
    FeedHealthResponse AlertsHealth,
    ScheduleStatusResponse Schedule,
    string Attribution);

internal static class LiveStatusEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/live/status", (LiveState state, ScheduleIndexHolder schedule, IClock clock) =>
        {
            var now = clock.GetCurrentInstant();
            var positions = state.Positions;
            var report = positions.LastReport;

            return Results.Ok(new LiveStatusResponse(
                positions.Vehicles.Count,
                report is null ? null : positions.FeedTime,
                ToResponse(state.PositionsHealth, now),
                report is null ? null : new CleaningResponse(
                    report.Received, report.Accepted, report.Rejected.ToDictionary(r => r.Key.ToString(), r => r.Value)),
                state.Alerts.Alerts.Count,
                ToResponse(state.AlertsHealth, now),
                new ScheduleStatusResponse(
                    schedule.IsLoaded, schedule.Index.TripCount, schedule.Index.Dates.Select(d => d.ToString("uuuu-MM-dd", null)).ToList(),
                    schedule.IsLoaded ? schedule.Index.LoadedAt : null, schedule.LastError),
                Attribution.ForPositions(positions.FeedTime)));
        });

    private static FeedHealthResponse ToResponse(FeedHealth h, Instant now) => new(
        h.LastSuccess, h.LastAttempt,
        h.LastSuccess is { } ok ? (int)(now - ok).TotalSeconds : null,
        h.LastError, h.ConsecutiveFailures);
}
