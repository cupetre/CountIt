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

    [Fact]
    public async Task First_account_is_the_owner()
    {
        var me = await (await _factory.CreateAuthedClientAsync()).GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.True(me.GetProperty("isOwner").GetBoolean());
    }

    [Fact]
    public async Task Invited_email_can_register_once_and_is_not_an_owner()
    {
        var owner = await _factory.CreateAuthedClientAsync();
        (await owner.PostAsJsonAsync("/api/invites", new { email = " Ana@Example.com " })).EnsureSuccessStatusCode();

        var ana = _factory.CreateClient();
        var credentials = new { email = "ana@example.com", password = ApiFactory.Password };
        Assert.Equal(HttpStatusCode.OK, (await ana.PostAsJsonAsync("/api/auth/register", credentials)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await ana.PostAsJsonAsync("/api/auth/register", credentials)).StatusCode);
        (await ana.PostAsJsonAsync("/api/auth/login?useCookies=true", credentials)).EnsureSuccessStatusCode();

        var me = await ana.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.False(me.GetProperty("isOwner").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/invites")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsJsonAsync("/api/invites", new { email = "friend@example.com" })).StatusCode);

        var list = await owner.GetFromJsonAsync<JsonElement>("/api/invites");
        var invite = Assert.Single(list.EnumerateArray());
        Assert.Equal("ana@example.com", invite.GetProperty("email").GetString());
        Assert.True(invite.GetProperty("joined").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync("/api/invites/ana@example.com")).StatusCode);
    }

    [Fact]
    public async Task Invites_reject_bad_and_repeated_emails_and_can_be_taken_back()
    {
        var owner = await _factory.CreateAuthedClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/invites", new { email = "not an email" })).StatusCode);
        (await owner.PostAsJsonAsync("/api/invites", new { email = "bo@example.com" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/invites", new { email = "BO@example.com" })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync("/api/invites/bo@example.com")).StatusCode);
        var bo = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = "bo@example.com", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Forbidden, bo.StatusCode);
    }

    [Fact]
    public async Task Emails_in_the_settings_are_invited_at_start()
    {
        var factory = new ApiFactory();
        factory.Setting("Auth:OwnerEmail", "owner@example.com");
        factory.Setting("Auth:InviteEmails", " Ana@Example.com, bo@example.com ,ana@example.com");
        await factory.InitializeAsync();
        try
        {
            var client = factory.CreateClient();
            foreach (var email in new[] { "ana@example.com", "bo@example.com" })
                Assert.Equal(HttpStatusCode.OK,
                    (await client.PostAsJsonAsync("/api/auth/register", new { email, password = ApiFactory.Password })).StatusCode);
            var stranger = await client.PostAsJsonAsync("/api/auth/register", new { email = "cy@example.com", password = ApiFactory.Password });
            Assert.Equal(HttpStatusCode.Forbidden, stranger.StatusCode);

            var owner = await factory.CreateAuthedClientAsync();
            var list = await owner.GetFromJsonAsync<JsonElement>("/api/invites");
            Assert.Equal(2, list.GetArrayLength());
        }
        finally
        {
            await ((IAsyncLifetime)factory).DisposeAsync();
        }
    }

    [Fact]
    public async Task Live_server_owner_comes_from_settings_even_after_others_join()
    {
        var factory = new ApiFactory();
        factory.Setting("Auth:OwnerEmail", "owner@example.com");
        await factory.InitializeAsync();
        try
        {
            var owner = await factory.CreateAuthedClientAsync();
            var me = await owner.GetFromJsonAsync<JsonElement>("/api/auth/me");
            Assert.True(me.GetProperty("isOwner").GetBoolean());
            (await owner.PostAsJsonAsync("/api/invites", new { email = "ana@example.com" })).EnsureSuccessStatusCode();
        }
        finally
        {
            await ((IAsyncLifetime)factory).DisposeAsync();
        }
    }
}