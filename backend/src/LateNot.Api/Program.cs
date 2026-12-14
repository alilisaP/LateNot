using LateNot.Api;
using LateNot.Live;
using LateNot.Map;
using LateNot.Notifications;
using LateNot.Planning;
using LateNot.Schedule;
using LateNot.SharedKernel;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScoped<ICurrentUser, FixedCurrentUser>();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();

builder.Services
    .AddScheduleModule(builder.Configuration)
    .AddPlanningModule(builder.Configuration)
    .AddLiveModule(builder.Configuration)
    .AddNotificationsModule(builder.Configuration)
    .AddMapModule(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Development always migrates; on a server set Database:MigrateOnStart=true (one instance, so no migration race).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStart"))
{
    await app.Services.MigrateScheduleAsync();
    await app.Services.MigrateNotificationsAsync();
}

app.MapHealthChecks("/health");

app.MapScheduleEndpoints()
    .MapPlanningEndpoints()
    .MapLiveEndpoints()
    .MapNotificationsEndpoints()
    .MapMapEndpoints();

app.Run();

public partial class Program;
