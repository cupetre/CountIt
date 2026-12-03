using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Pantry.Api.Common;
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
        var p = (await Client(StubHttpHandler.FromFixture("off-search-jogurt.json")).SearchAsync("jogurt navadni", default))[0];
        Assert.Equal("20906443", p.Code);
        Assert.Equal("Pilos", p.Brand);
        Assert.Equal(new Nutrition(59m, 3.3m, 4.3m, 3.2m, 0m, 4.3m, 0.1m), p.Per100);
        Assert.Equal('B', p.NutriScore);
    }

    [Fact]
    public async Task Off_skips_hits_without_energy_and_ignores_unknown_grade()
    {
        var p = (await Client(StubHttpHandler.FromJson("""
            {"products":[
              {"code":"1","product_name":"No data","nutriments":{}},
              {"code":"00000002","product_name":"Skyr","nutriscore_grade":"unknown","nova_group":3,
               "nutriments":{"energy-kcal_100g":"63","proteins_100g":11}}]}
            """)).SearchAsync("skyr", default))[0];
        Assert.Equal("00000002", p.Code);
        Assert.Equal(63m, p.Per100!.Kcal);
        Assert.Null(p.NutriScore);
        Assert.Equal(3, p.Nova);
    }

    [Fact]
    public async Task Off_sends_contact_user_agent()
    {
        var stub = StubHttpHandler.FromFixture("off-search-jogurt.json");
        await Client(stub).SearchAsync("jogurt", default);
        Assert.Equal("Pantry/1.0 (me@example.com)", stub.Requests[0].Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Off_outage_returns_nothing_instead_of_failing() =>
        Assert.Empty(await Client(StubHttpHandler.FromJson("<html>", HttpStatusCode.ServiceUnavailable))
            .SearchAsync("jogurt", default));

    [Fact]
    public async Task Off_barcode_lookup_works_without_nutrition()
    {
        var p = await Client(StubHttpHandler.FromJson("""
            {"status":1,"product":{"code":"42","product_name":"Vinegar","quantity":"1 l","product_quantity":"1000","categories_tags":["en:condiments"]}}
            """)).FindByBarcodeAsync("42", default);
        Assert.Equal(("Vinegar", 1000m, Unit.Ml, FoodCategory.Condiments), (p!.Name, p.PackAmount, p.PackUnit, p.Category));
        Assert.Null(p.Per100);
    }

    [Fact]
    public async Task Off_unknown_barcode_is_null() =>
        Assert.Null(await Client(StubHttpHandler.FromJson("""{"status":0}""", HttpStatusCode.NotFound)).FindByBarcodeAsync("42", default));

    [Fact]
    public async Task Off_searches_are_spaced_out()
    {
        var client = Client(StubHttpHandler.FromFixture("off-search-jogurt.json"), gapSeconds: 0.3);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await client.SearchAsync("a", default);
        await client.SearchAsync("b", default);
        Assert.True(watch.Elapsed.TotalSeconds >= 0.29);
    }
}
