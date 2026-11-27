using FluentValidation;
using LateNot.Schedule.Contracts;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.ListEvents;
using LateNot.Schedule.Features.ListPlaces;
using LateNot.Schedule.Features.Settings;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LateNot.Schedule;

public static class ScheduleModule
{
    public static IServiceCollection AddScheduleModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<OwnerStampingInterceptor>();
        services.AddDbContext<ScheduleDbContext>((sp, options) =>
        {
            var connectionString = configuration.GetConnectionString("Postgres")
                ?? throw new InvalidOperationException(
                    "ConnectionStrings:Postgres is not set. Use user-secrets or the ConnectionStrings__Postgres environment variable.");
            options.UseNpgsql(connectionString, o => o.UseNetTopologySuite().UseNodaTime().ConfigureScheduleMigrations());
            options.AddInterceptors(sp.GetRequiredService<OwnerStampingInterceptor>());
        });
        services.AddScoped<IScheduleReader, ScheduleReader>();
        services.AddValidatorsFromAssemblyContaining<ScheduleDbContext>(includeInternalTypes: true);
        return services;
    }

    public static IEndpointRouteBuilder MapScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        AddPlaceEndpoint.Map(app);
        ListPlacesEndpoint.Map(app);
        AddEventEndpoint.Map(app);
        ListEventsEndpoint.Map(app);
        SettingsEndpoints.Map(app);
        return app;
    }

    /// <summary>Applies pending Schedule migrations. Intended for development and tests only.</summary>
    public static async Task MigrateScheduleAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ScheduleDbContext>();
        await db.Database.MigrateAsync();
    }
}
