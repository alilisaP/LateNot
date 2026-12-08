using System.Net.Http.Json;
using LateNot.Live.Contracts;
using LateNot.Notifications.Features.Telegram;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;

namespace LateNot.Integration.Tests;

/// <summary>The /alerts and /here commands and shared locations, with a scripted planner and alerts feed behind the bot.</summary>
public class BotCommandsTests : IClassFixture<LateNotApiFactory>
{
    private readonly LateNotApiFactory _baseFactory;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly ScriptedPlans _plans = new();
    private readonly ScriptedAlerts _alerts = new();

    public BotCommandsTests(LateNotApiFactory factory)
    {
        _baseFactory = factory;
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<ILeavePlanProvider>();
            s.AddSingleton<ILeavePlanProvider>(_plans);
            s.RemoveAll<ILiveAlerts>();
            s.AddSingleton<ILiveAlerts>(_alerts);
        }));
    }

    private HttpClient ClientFor(Guid user)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, user.ToString());
        return client;
    }

    private async Task<T> AsUser<T>(Guid user, Func<BotCommandHandler, Task<T>> action)
    {
        T result = default!;
        await _baseFactory.RunAsUserAsync(user, async _ =>
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            AmbientUser.Current.Value = user;
            result = await action(scope.ServiceProvider.GetRequiredService<BotCommandHandler>());
        });
        return result;
    }

    /// <summary>A user with a linked chat (4242) and, optionally, a "Lecture" at PJATK that starts in <paramref name="hoursFromNow"/> hours.</summary>
    private async Task<Guid> LinkedUser(double? hoursFromNow = null)
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        if (hoursFromNow is { } hours)
        {
            var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("PJATK", 52.22, 21.01, null)))
                .Content.ReadFromJsonAsync<PlaceResponse>();
            var start = DateTimeOffset.UtcNow.AddHours(hours);
            var created = await client.PostAsJsonAsync("/events", new AddEventRequest("Lecture", place!.Id, start, start.AddHours(1), "Europe/Warsaw"));
            created.EnsureSuccessStatusCode();
        }

        var link = await (await client.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>();
        await AsUser(user, h => h.HandleAsync(4242, $"/start {link!.Code}"));
        return user;
    }

    private static LeaveInfo Plan(string line = "17", int leaveInMinutes = 30, int walkMinutes = 5)
    {
        var now = SystemClock.Instance.GetCurrentInstant();
        var leave = now + Duration.FromMinutes(leaveInMinutes);
        var board = leave + Duration.FromMinutes(walkMinutes);
        return new LeaveInfo(Guid.NewGuid(), "Lecture", "Your location", "PJATK", "Europe/Warsaw", leave, now + Duration.FromHours(2),
            now + Duration.FromMinutes(110), board + Duration.FromMinutes(20),
        [
            new LeaveStep("Walk", null, null, "Your location", "Stop", leave, board),
            new LeaveStep("Tram", line, "Dokąd", "Stop", "PJATK", board, board + Duration.FromMinutes(20)),
        ]);
    }

    // ---- /here and shared locations

    [Fact]
    public async Task Here_asks_the_linked_chat_to_share_its_location_and_strangers_get_nothing()
    {
        var user = await LinkedUser();

        Assert.Equal(BotCommandHandler.ShareLocationPrompt, await AsUser(user, h => h.HandleAsync(4242, "/here")));
        Assert.Null(await AsUser(user, h => h.HandleAsync(999, "/here")));
    }

    [Fact]
    public async Task A_shared_location_plans_the_next_event_from_there()
    {
        var user = await LinkedUser(hoursFromNow: 48);
        _plans.FromStatus = new PlanStatus(Plan(), null);

        var reply = await AsUser(user, h => h.HandleLocationAsync(4242, 52.2100, 21.0200));

        Assert.StartsWith("From your location: Lecture\nLeave in", reply);
        Assert.Contains("Be at PJATK by", reply);
        Assert.Contains("• Tram 17 towards Dokąd", reply);
        var call = Assert.Single(_plans.FromCalls);
        Assert.Equal((52.2100, 21.0200), (call.Latitude, call.Longitude));
    }

    [Fact]
    public async Task A_shared_location_from_another_chat_is_ignored_and_never_reaches_the_planner()
    {
        var user = await LinkedUser(hoursFromNow: 48);

        Assert.Null(await AsUser(user, h => h.HandleLocationAsync(999, 52.2, 21.0)));
        Assert.Empty(_plans.FromCalls);
    }

    [Fact]
    public async Task A_shared_location_before_linking_is_ignored()
    {
        Assert.Null(await AsUser(Guid.NewGuid(), h => h.HandleLocationAsync(4242, 52.2, 21.0)));
        Assert.Empty(_plans.FromCalls);
    }

    [Fact]
    public async Task A_shared_location_with_nothing_planned_says_so()
    {
        var user = await LinkedUser();
        Assert.Equal("No events in the next 7 days to plan for.", await AsUser(user, h => h.HandleLocationAsync(4242, 52.2, 21.0)));
    }

    [Fact]
    public async Task A_shared_location_with_no_journey_in_time_says_so()
    {
        var user = await LinkedUser(hoursFromNow: 48);
        _plans.FromStatus = PlanStatus.Nothing;

        Assert.Equal("Lecture: no journey from your location gets you there in time.",
            await AsUser(user, h => h.HandleLocationAsync(4242, 52.2, 21.0)));
    }

    [Fact]
    public async Task A_shared_location_when_the_planner_is_down_says_so()
    {
        var user = await LinkedUser(hoursFromNow: 48);
        _plans.Fail = true;

        Assert.Equal("Route planner unavailable right now.", await AsUser(user, h => h.HandleLocationAsync(4242, 52.2, 21.0)));
    }

    // ---- /alerts

    [Fact]
    public async Task Alerts_shows_the_full_text_of_notices_on_the_lines_of_the_next_trips()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Status = new PlanStatus(Plan("181"), null);
        _alerts.All.Add(new LineAlert("A/1", "Remont nawierzchni przystanku PL. WILSONA 18", "Zostaje zawieszone funkcjonowanie przystanku.\r\n\r\nPrzepraszamy.", ["181"], "Other"));
        _alerts.All.Add(new LineAlert("A/2", "Inna linia", "Nie dla ciebie", ["303"], "Other"));

        var reply = await AsUser(user, h => h.HandleAsync(4242, "/alerts"));

        Assert.Equal(
            "Service notice on the lines of your next trips (Tram 181):\n\n" +
            "• Tram 181: Remont nawierzchni przystanku PL. WILSONA 18\n" +
            "Zostaje zawieszone funkcjonowanie przystanku.\n\n" +
            "Przepraszamy.",
            reply);
        Assert.Equal(["181"], _alerts.LastLines);
    }

    [Fact]
    public async Task Alerts_with_nothing_on_your_lines_says_which_lines_were_checked()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Status = new PlanStatus(Plan("17"), null);
        _alerts.All.Add(new LineAlert("A/2", "Inna linia", null, ["303"], "Other"));

        Assert.Equal("No service notices on 17 for your next trips.", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_looks_at_a_late_journey_too()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Status = new PlanStatus(null, Plan("17"));
        _alerts.All.Add(new LineAlert("A/1", "Objazd", null, ["17"], "Other"));

        Assert.Contains("• Tram 17: Objazd", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_without_upcoming_events_says_so()
    {
        var user = await LinkedUser();
        Assert.Equal("No events in the next 36 hours, so no journeys to check.", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_for_events_without_a_plan_explains_why()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Status = PlanStatus.Nothing;

        Assert.StartsWith("No journeys planned for your next events", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_for_a_walk_only_journey_has_no_lines_to_check()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        var walk = Plan() with { Steps = [new LeaveStep("Walk", null, null, "Home", "PJATK", SystemClock.Instance.GetCurrentInstant(), SystemClock.Instance.GetCurrentInstant() + Duration.FromMinutes(20))] };
        _plans.Status = new PlanStatus(walk, null);

        Assert.Equal("Your next journeys are walks only, so no service notices apply.", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_when_the_planner_is_down_says_so()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Fail = true;

        Assert.Equal("Route planner unavailable right now.", await AsUser(user, h => h.HandleAsync(4242, "/alerts")));
    }

    [Fact]
    public async Task Alerts_are_not_shown_to_other_chats()
    {
        var user = await LinkedUser(hoursFromNow: 5);
        _plans.Status = new PlanStatus(Plan(), null);
        _alerts.All.Add(new LineAlert("A/1", "Objazd", null, ["17"], "Other"));

        Assert.Null(await AsUser(user, h => h.HandleAsync(999, "/alerts")));
    }

    private sealed class ScriptedPlans : ILeavePlanProvider
    {
        public PlanStatus Status { get; set; } = PlanStatus.Nothing;
        public PlanStatus FromStatus { get; set; } = PlanStatus.Nothing;
        public bool Fail { get; set; }
        public List<(Guid EventId, double Latitude, double Longitude)> FromCalls { get; } = [];

        public Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult(Status.OnTime);

        public Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LeaveInfo>>(Status.OnTime is { } info ? [info] : []);

        public Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Fail ? throw new LeavePlanUnavailableException("otp down") : Task.FromResult(Status);

        public Task<PlanStatus> GetPlanStatusFromAsync(Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default)
        {
            FromCalls.Add((eventId, latitude, longitude));
            return Fail ? throw new LeavePlanUnavailableException("otp down") : Task.FromResult(FromStatus);
        }
    }

    private sealed class ScriptedAlerts : ILiveAlerts
    {
        public List<LineAlert> All { get; } = [];
        public IReadOnlyCollection<string>? LastLines { get; private set; }

        public IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to)
        {
            LastLines = lines;
            return All.Where(a => a.Lines.Any(l => lines.Contains(l, StringComparer.OrdinalIgnoreCase))).ToList();
        }
    }
}
