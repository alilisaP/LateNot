using LateNot.Notifications.Domain;
using LateNot.Notifications.Features.Reminders;
using LateNot.Notifications.Features.Telegram;
using LateNot.Notifications.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;
using Telegram.Bot;

namespace LateNot.Notifications;

public static class NotificationsModule
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<OwnerStampingInterceptor>();
        services.AddDbContext<NotificationsDbContext>((sp, options) =>
        {
            var connectionString = configuration.GetConnectionString("Postgres")
                ?? throw new InvalidOperationException(
                    "ConnectionStrings:Postgres is not set. Use user-secrets or the ConnectionStrings__Postgres environment variable.");
            options.UseNpgsql(connectionString, o => o.UseNodaTime()
                .MigrationsHistoryTable("__EFMigrationsHistory", NotificationsDbContext.SchemaName));
            options.AddInterceptors(sp.GetRequiredService<OwnerStampingInterceptor>());
        });

        services.TryAddSingleton<IClock>(SystemClock.Instance);
        services.AddScoped<IReminderLog, EfReminderLog>();
        services.AddScoped<IPlanNoticeStore, EfPlanNoticeStore>();
        services.AddScoped<IAlertNoticeStore, EfAlertNoticeStore>();
        services.AddScoped<AlertNotifier>();
        services.AddScoped<BotCommandHandler>();
        services.AddScoped<ReminderService>();
        services.AddSingleton(new LeaveInfoCache(Duration.FromMinutes(10), nearTtl: Duration.FromSeconds(45)));

        services.Configure<TelegramOptions>(configuration.GetSection(TelegramOptions.SectionName));
        var token = configuration[$"{TelegramOptions.SectionName}:{nameof(TelegramOptions.BotToken)}"];
        if (string.IsNullOrWhiteSpace(token))
        {
            // No bot configured: the API still runs, there is simply nobody to send reminders to.
            services.AddScoped<INotificationChannel, NullNotificationChannel>();
            services.AddSingleton<IBotIdentity, NoBotIdentity>();
        }
        else
        {
            services.AddSingleton<ITelegramBotClient>(new TelegramBotClient(token));
            services.AddSingleton<IBotIdentity, TelegramBotIdentity>();
            services.AddScoped<INotificationChannel, TelegramNotificationChannel>();
            services.AddHostedService<TelegramBotService>();
            services.AddHostedService<ReminderWorker>();
        }

        return services;
    }

    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        LinkTelegramEndpoint.Map(app);
        return app;
    }

    /// <summary>Applies pending Notifications migrations. Intended for development and tests only.</summary>
    public static async Task MigrateNotificationsAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        await db.Database.MigrateAsync();
    }
}
