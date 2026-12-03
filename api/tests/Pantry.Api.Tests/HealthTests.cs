using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests;

public class HealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Health_returns_ok()
    {
        var res = await factory.CreateClient().GetAsync("/api/health");
        res.EnsureSuccessStatusCode();
        Assert.Equal("""{"status":"ok"}""", await res.Content.ReadAsStringAsync());
    }
}
