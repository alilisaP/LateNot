using LateNot.Planning.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Planning.Features.Today;
using LateNot.Planning.Infrastructure.Otp;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;
using Microsoft.Extensions.Options;

namespace LateNot.Planning;

public static class PlanningModule
{
    public static IServiceCollection AddPlanningModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OtpOptions>(configuration.GetSection(OtpOptions.SectionName));
        services.AddHttpClient<IJourneyPlanner, OtpJourneyPlanner>((sp, client) =>
                client.BaseAddress = new Uri(sp.GetRequiredService<IOptions<OtpOptions>>().Value.BaseUrl))
            .AddStandardResilienceHandler();
        services.TryAddSingleton<IClock>(SystemClock.Instance);
        services.AddScoped<EventPlanner>();
        services.AddScoped<DayPlanner>();
        services.AddScoped<ILeavePlanProvider, LeavePlanProvider>();
        return services;
    }

    public static IEndpointRouteBuilder MapPlanningEndpoints(this IEndpointRouteBuilder app)
    {
        PlanEventEndpoint.Map(app);
        TodayEndpoint.Map(app);
        return app;
    }
}
