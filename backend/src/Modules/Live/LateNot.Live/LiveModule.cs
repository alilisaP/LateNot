using LateNot.Live.Contracts;
using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Status;
using LateNot.Live.Features.Trips;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;

namespace LateNot.Live;

public static class LiveModule
{
    public static IServiceCollection AddLiveModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<LiveOptions>(configuration.GetSection(LiveOptions.SectionName));
        services.TryAddSingleton<IClock>(SystemClock.Instance);

        services.AddSingleton<LiveState>();
        services.AddSingleton(new PositionCleaner());
        services.AddSingleton<FeedPoller>();
        services.AddSingleton<ScheduleIndexHolder>();
        services.AddSingleton<TripTracker>();
        services.AddSingleton<ILiveDelays, LiveDelays>();
        services.AddSingleton<ILiveAlerts, LiveAlerts>();

        // Retries, circuit breaker and timeouts come from the standard resilience handler (Polly). The poll interval is
        // 15 s, so keep the whole attempt inside it.
        services.AddHttpClient<IFeedFetcher, HttpFeedFetcher>(http =>
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("LateNot/0.1");
                http.MaxResponseContentBufferSize = 20 * 1024 * 1024;
            })
            .AddStandardResilienceHandler(o =>
            {
                o.AttemptTimeout.Timeout = TimeSpan.FromSeconds(8);
                o.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(20);
                o.Retry.MaxRetryAttempts = 2;
                o.Retry.Delay = TimeSpan.FromSeconds(1);
                o.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
            });

        var enabled = configuration.GetValue($"{LiveOptions.SectionName}:{nameof(LiveOptions.Enabled)}", true);
        if (enabled)
        {
            services.AddHostedService<LivePollingWorker>();
            services.AddHostedService<ScheduleReloadWorker>();
        }

        return services;
    }

    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder app)
    {
        LiveStatusEndpoint.Map(app);
        TripEndpoints.Map(app);
        return app;
    }
}
