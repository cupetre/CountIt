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
        var container = new PostgreSqlBuilder("postgres:17").Build();
        await container.StartAsync();
        return container;
    });

    private readonly List<Action<IServiceCollection>> _overrides = [];
    private string _connectionString = "";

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
        builder.ConfigureTestServices(services => _overrides.ForEach(apply => apply(services)));
    }

    // The login cookie is Secure, so clients must talk https.
    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.BaseAddress = new Uri("https://localhost");
    }

    Task IAsyncLifetime.DisposeAsync() => base.DisposeAsync().AsTask();
}
