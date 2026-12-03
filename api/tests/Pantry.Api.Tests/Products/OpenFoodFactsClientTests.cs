using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Products;

public class OpenFoodFactsClientTests
{
    private static OpenFoodFactsClient Client(StubHttpHandler handler, double gapSeconds = 0)
    {
        var options = new OpenFoodFactsOptions { ContactEmail = "me@example.com", SearchGapSeconds = gapSeconds };
        return new(new HttpClient(handler) { BaseAddress = new Uri("https://off.test") }, Options.Create(options),
            new OpenFoodFactsThrottle(Options.Create(options)), NullLogger<OpenFoodFactsClient>.Instance);
    }

    [Fact]
    public async Task Off_maps_nutriments_and_grades()
    {
        var p = await Client(StubHttpHandler.FromFixture("off-search-jogurt.json")).SearchBestAsync("jogurt navadni", default);
        Assert.Equal("20906443", p!.Code);
        Assert.Equal("Pilos", p.Brand);
        Assert.Equal(new Nutrition(59m, 3.3m, 4.3m, 3.2m, 0m, 4.3m, 0.1m), p.Per100);
        Assert.Equal('B', p.NutriScore);
    }

    [Fact]
    public async Task Off_skips_hits_without_energy_and_ignores_unknown_grade()
    {
        var p = await Client(StubHttpHandler.FromJson("""
            {"products":[
              {"code":"1","product_name":"No data","nutriments":{}},
              {"code":"2","product_name":"Skyr","nutriscore_grade":"unknown","nova_group":3,
               "nutriments":{"energy-kcal_100g":"63","proteins_100g":11}}]}
            """)).SearchBestAsync("skyr", default);
        Assert.Equal("2", p!.Code);
        Assert.Equal(63m, p.Per100.Kcal);
        Assert.Null(p.NutriScore);
        Assert.Equal(3, p.Nova);
    }

    [Fact]
    public async Task Off_sends_contact_user_agent()
    {
        var stub = StubHttpHandler.FromFixture("off-search-jogurt.json");
        await Client(stub).SearchBestAsync("jogurt", default);
        Assert.Equal("Pantry/1.0 (me@example.com)", stub.Requests[0].Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Off_outage_returns_null_instead_of_failing() =>
        Assert.Null(await Client(StubHttpHandler.FromJson("<html>", HttpStatusCode.ServiceUnavailable))
            .SearchBestAsync("jogurt", default));

    [Fact]
    public async Task Off_searches_are_spaced_out()
    {
        var client = Client(StubHttpHandler.FromFixture("off-search-jogurt.json"), gapSeconds: 0.3);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await client.SearchBestAsync("a", default);
        await client.SearchBestAsync("b", default);
        Assert.True(watch.Elapsed.TotalSeconds >= 0.29);
    }
}
