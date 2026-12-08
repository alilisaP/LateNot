using LateNot.SharedKernel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LateNot.Integration.Tests;

/// <summary>Boots the real API against a throwaway PostGIS container; the current user comes from the X-Test-User header.</summary>
public sealed class LateNotApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string UserHeader = "X-Test-User";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgis/postgis:16-3.4").Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await WaitUntilAcceptingConnectionsAsync();
    }

    /// <summary>The postgis image restarts the server once during init, so the first "ready" can be premature.</summary>
    private async Task WaitUntilAcceptingConnectionsAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            try
            {
                await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
                await connection.OpenAsync();
                return;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(500);
            }
        }
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development"); // applies the Schedule migrations on startup
        builder.UseSetting("ConnectionStrings:Postgres", _postgres.GetConnectionString());
        builder.UseSetting("CalendarSync:Enabled", "false"); // tests drive syncs explicitly
        builder.UseSetting("Live:Enabled", "false"); // tests must never call the real feeds
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICurrentUser>();
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, HeaderCurrentUser>();
        });
    }

    /// <summary>Runs <paramref name="action"/> in a DI scope as <paramref name="userId"/>, without an HTTP request (like a background job).</summary>
    public async Task RunAsUserAsync(Guid userId, Func<IServiceProvider, Task> action)
    {
        AmbientUser.Current.Value = userId;
        try
        {
            await using var scope = Services.CreateAsyncScope();
            await action(scope.ServiceProvider);
        }
        finally
        {
            AmbientUser.Current.Value = null;
        }
    }

    public HttpClient CreateClientFor(Guid userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add(UserHeader, userId.ToString());
        return client;
    }
}

internal static class AmbientUser
{
    public static readonly AsyncLocal<Guid?> Current = new();
}

internal sealed class HeaderCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId => accessor.HttpContext is { } http
        ? Guid.Parse(http.Request.Headers[LateNotApiFactory.UserHeader].Single()!)
        : AmbientUser.Current.Value ?? throw new InvalidOperationException("No HTTP request and no ambient test user.");
}
