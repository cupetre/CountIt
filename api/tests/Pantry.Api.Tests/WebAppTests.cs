using System.Net;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests;

/// <summary>The API also serves the finished web app, so one program is all the phone needs.</summary>
public class WebAppTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private readonly string _root = Directory.CreateTempSubdirectory("pantry-web").FullName;

    public Task InitializeAsync()
    {
        File.WriteAllText(Path.Combine(_root, "index.html"), "<app-root></app-root>");
        File.WriteAllText(Path.Combine(_root, "main-ABC.js"), "console.log(1)");
        _factory.Setting("Web:Root", _root);
        return _factory.InitializeAsync();
    }

    public Task DisposeAsync() => ((IAsyncLifetime)_factory).DisposeAsync();

    [Theory]
    [InlineData("/")]
    [InlineData("/inventory/123")]
    public async Task App_pages_get_the_app(string path)
    {
        var res = await _factory.CreateClient().GetAsync(path);
        Assert.Equal("<app-root></app-root>", await res.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", res.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Files_are_served() =>
        Assert.Equal("console.log(1)", await _factory.CreateClient().GetStringAsync("/main-ABC.js"));

    [Fact]
    public async Task Unknown_api_address_is_not_found_instead_of_the_app() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateClient().GetAsync("/api/nothing")).StatusCode);

    [Fact]
    public async Task Api_still_answers() =>
        (await _factory.CreateClient().GetAsync("/api/health")).EnsureSuccessStatusCode();
}
