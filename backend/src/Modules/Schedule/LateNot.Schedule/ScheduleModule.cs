using FluentValidation;
using LateNot.Schedule.Contracts;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.EditEvent;
using LateNot.Schedule.Features.EditPlace;
using LateNot.Schedule.Features.Calendars;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.Extensions.Options;
using LateNot.Schedule.Features.ListEvents;
using LateNot.Schedule.Features.ListPlaces;
using LateNot.Schedule.Features.Settings;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;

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
        services.TryAddSingleton<IClock>(SystemClock.Instance);
        services.AddScoped<IScheduleReader, ScheduleReader>();
        services.Configure<GeocodingOptions>(configuration.GetSection(GeocodingOptions.SectionName));
        services.Configure<CalendarSyncOptions>(configuration.GetSection(CalendarSyncOptions.SectionName));
        services.AddSingleton<NominatimThrottle>();
        services.AddSingleton<UnknownLocationCache>();
        services.AddHttpClient<IGeocoder, NominatimGeocoder>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<GeocodingOptions>>().Value;
            http.BaseAddress = new Uri(o.BaseUrl);
            // Nominatim's policy wants an identifying User-Agent; a contact is added only if the user configured one.
            http.DefaultRequestHeaders.UserAgent.ParseAdd(
                string.IsNullOrWhiteSpace(o.Contact) ? "LateNot/0.1" : $"LateNot/0.1 ({o.Contact})");
            http.Timeout = TimeSpan.FromSeconds(15);
        });
        // The feed address is a secret, so the client's own request logging (which prints the address) is switched off.
        services.AddHttpClient<ICalendarFetcher, CalendarFeedFetcher>(http =>
            {
                http.Timeout = TimeSpan.FromSeconds(30);
                http.DefaultRequestHeaders.UserAgent.ParseAdd("LateNot/0.1");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AutomaticDecompression = System.Net.DecompressionMethods.All,
                MaxAutomaticRedirections = 3,
            })
            .RemoveAllLoggers();
        services.AddScoped<LocationResolver>();
        services.AddScoped<CalendarSyncService>();
        if (configuration.GetValue($"{CalendarSyncOptions.SectionName}:{nameof(CalendarSyncOptions.Enabled)}", true))
            services.AddHostedService<CalendarSyncWorker>();
        services.AddValidatorsFromAssemblyContaining<ScheduleDbContext>(includeInternalTypes: true);
        return services;
    }

    public static IEndpointRouteBuilder MapScheduleEndpoints(this IEndpointRouteBuilder app)
    {
        AddPlaceEndpoint.Map(app);
        ListPlacesEndpoint.Map(app);
        EditPlaceEndpoints.Map(app);
        AddEventEndpoint.Map(app);
        EditEventEndpoints.Map(app);
        ListEventsEndpoint.Map(app);
        SettingsEndpoints.Map(app);
        CalendarEndpoints.Map(app);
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
