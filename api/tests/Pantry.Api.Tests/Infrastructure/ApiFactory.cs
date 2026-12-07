using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Pantry.Api.Tests.Infrastructure;

/// <summary>Boots the real API on its own database. All factories share one Postgres container.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly Lazy<Task<PostgreSqlContainer>> Container = new(async () =>
    {
        var container = new PostgreSqlBuilder("postgres:17")
            // Every test has its own database and so its own connections.
            .WithCommand("-c", "max_connections=500").Build();
        await container.StartAsync();
        return container;
    });

    public const string Email = "owner@example.com";
    public const string Password = "Test-password-1";

    private readonly List<Action<IServiceCollection>> _overrides = [];
    private readonly Dictionary<string, string> _settings = [];

    public void Setting(string key, string value) => _settings[key] = value;
    private string _connectionString = "";

    // The login cookie is Secure, so clients must talk https.
    public ApiFactory() => ClientOptions.BaseAddress = new Uri("https://localhost");

    /// <summary>Swaps a service for a fake. Call before the first client or service is created.</summary>
    public void Replace<TService>(TService impl) where TService : class =>
        _overrides.Add(s =>
        {
            s.RemoveAll<TService>();
            s.AddSingleton(impl);
        });

    public virtual async Task InitializeAsync()
    {
        var container = await Container.Value;
        _connectionString = new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = $"test_{Guid.NewGuid():N}",
            MaxPoolSize = 10,
        }.ConnectionString;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Db", _connectionString);
        builder.UseSetting("Catalogue:SeedPlainFoods", "false"); // tests that want them add them
        foreach (var (key, value) in _settings) builder.UseSetting(key, value);
        builder.ConfigureTestServices(services => _overrides.ForEach(apply => apply(services)));
    }

    /// <summary>A client signed in as the only user, who is registered on first use.</summary>
    public async Task<HttpClient> CreateAuthedClientAsync()
    {
        var client = CreateClient();
        var credentials = new { email = Email, password = Password };
        await client.PostAsJsonAsync("/api/auth/register", credentials); // 403 when already registered
        (await client.PostAsJsonAsync("/api/auth/login?useCookies=true", credentials)).EnsureSuccessStatusCode();
        return client;
    }

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();
}
