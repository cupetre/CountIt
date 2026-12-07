using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Auth;

// Each test needs its own empty database, so each gets its own factory.
public class AuthTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private static readonly object Owner = new { email = "owner@example.com", password = ApiFactory.Password };

    public Task InitializeAsync() => _factory.InitializeAsync();
    public Task DisposeAsync() => ((IAsyncLifetime)_factory).DisposeAsync();

    [Fact]
    public async Task Register_first_user_succeeds()
    {
        var res = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", Owner);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }

    [Fact]
    public async Task Register_second_user_returns_403()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register", Owner);
        var res = await client.PostAsJsonAsync("/api/auth/register",
            new { email = "other@example.com", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
    }

    [Fact]
    public async Task Live_server_only_lets_the_owner_register()
    {
        var factory = new ApiFactory();
        factory.Setting("Auth:OwnerEmail", "owner@example.com");
        await factory.InitializeAsync();
        try
        {
            var client = factory.CreateClient();
            var stranger = await client.PostAsJsonAsync("/api/auth/register", new { email = "someone@example.com", password = ApiFactory.Password });
            Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);
            var owner = await client.PostAsJsonAsync("/api/auth/register", new { email = "Owner@Example.com", password = ApiFactory.Password });
            Assert.Equal(HttpStatusCode.OK, owner.StatusCode);
        }
        finally
        {
            await ((IAsyncLifetime)factory).DisposeAsync();
        }
    }

    [Fact]
    public async Task Me_without_cookie_returns_401()
    {
        var res = await _factory.CreateClient().GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Me_after_login_returns_email()
    {
        var client = await _factory.CreateAuthedClientAsync();
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal(ApiFactory.Email, me.GetProperty("email").GetString());
        Assert.NotEqual(Guid.Empty, me.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Login_cookie_is_locked_down_and_lasts_30_days()
    {
        var client = _factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/register", Owner);
        var res = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", Owner);
        var cookie = Assert.Single(res.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("secure", cookie);
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        var expires = DateTimeOffset.Parse(cookie.Split("expires=")[1].Split(';')[0]);
        Assert.InRange(expires - DateTimeOffset.UtcNow, TimeSpan.FromDays(29), TimeSpan.FromDays(31));
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var client = await _factory.CreateAuthedClientAsync();
        (await client.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }
}
