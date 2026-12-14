using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Planning.Features.Today;

internal static class TodayEndpoint
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/today", async (DayPlanner planner, IClock clock, CancellationToken ct) =>
            Results.Ok(await planner.BuildAsync(clock.GetCurrentInstant().InZone(DayPlanner.Zone).Date, ct)));

        app.MapGet("/days/{date}", async (string date, DayPlanner planner, CancellationToken ct) =>
        {
            var parsed = LocalDatePattern.Iso.Parse(date);
            return parsed.Success
                ? Results.Ok(await planner.BuildAsync(parsed.Value, ct))
                : Results.ValidationProblem(new Dictionary<string, string[]> { ["date"] = ["Use the form yyyy-MM-dd, e.g. 2026-12-09."] });
        });
    }
}
