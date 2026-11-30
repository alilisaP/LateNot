using LateNot.Planning.Domain;
using LateNot.Planning.Infrastructure.Otp;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;

namespace LateNot.Planning.Tests;

/// <summary>Runs only when OTP_URL is set, e.g. <c>OTP_URL=http://localhost:8080/ dotnet test --filter LiveOtp</c>.</summary>
public sealed class LiveOtpFactAttribute : FactAttribute
{
    public LiveOtpFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OTP_URL")))
            Skip = "Set OTP_URL to run against a real OpenTripPlanner (docker compose up -d otp).";
    }
}

public class LiveOtpTests
{
    [LiveOtpFact]
    public async Task Real_otp_returns_itineraries_that_arrive_in_time()
    {
        var http = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("OTP_URL")!) };
        var planner = new OtpJourneyPlanner(http, NullLogger<OtpJourneyPlanner>.Instance);

        var warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
        var tomorrow = SystemClock.Instance.GetCurrentInstant().InZone(warsaw).Date.PlusDays(1);
        var arriveBy = tomorrow.At(new LocalTime(10, 15)).InZoneLeniently(warsaw).ToInstant();

        var itineraries = await planner.PlanArriveByAsync(new JourneyRequest(
            new GeoPoint(52.1520, 21.0340), new GeoPoint(52.2226, 21.0100), arriveBy));

        Assert.NotEmpty(itineraries);
        Assert.All(itineraries, i => Assert.True(i.End <= arriveBy, $"{i.End} is after {arriveBy}"));
        Assert.Contains(itineraries, i => i.Legs.Any(l => l.IsTransit && l.TripId is not null));
    }

    [LiveOtpFact]
    public async Task Real_otp_depart_after_returns_trips_that_leave_no_earlier_than_asked()
    {
        var http = new HttpClient { BaseAddress = new Uri(Environment.GetEnvironmentVariable("OTP_URL")!) };
        var planner = new OtpJourneyPlanner(http, NullLogger<OtpJourneyPlanner>.Instance);
        var earliest = SystemClock.Instance.GetCurrentInstant() + Duration.FromHours(1);

        var itineraries = await planner.PlanDepartAfterAsync(new DepartAfterRequest(
            new GeoPoint(52.2503, 20.9779), new GeoPoint(52.2348, 20.9994), earliest));

        Assert.NotEmpty(itineraries);
        Assert.All(itineraries, i => Assert.True(i.Start >= earliest - Duration.FromMinutes(1), $"{i.Start} is before {earliest}"));
    }
}
