using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Products;

public class UsdaClientTests
{
    private static UsdaClient Client(StubHttpHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://usda.test") },
            new ConfigurationBuilder().AddInMemoryCollection([new("Usda:ApiKey", "k")]).Build(),
            NullLogger<UsdaClient>.Instance);

    private static string Food(string nutrients) =>
        $$"""{"foods":[{"fdcId":7,"description":"Food","foodNutrients":[{{nutrients}}]}]}""";

    [Fact]
    public async Task Usda_maps_recorded_response()
    {
        var food = (await Client(StubHttpHandler.FromFixture("usda-search-chicken.json"))
            .SearchGenericAsync("chicken breast raw", default))[0];
        Assert.Equal("2646170", food.FdcId);
        Assert.Equal(22.5m, food.Per100.ProteinG);
        Assert.Equal(107.37m, food.Per100.Kcal); // no 208 in the response: 4×22.5 + 9×1.93
    }

    [Fact]
    public async Task Usda_computes_kcal_when_208_missing()
    {
        var food = (await Client(StubHttpHandler.FromJson(Food("""
            {"nutrientNumber":"203","value":20},{"nutrientNumber":"205","value":0},{"nutrientNumber":"204","value":2}
            """))).SearchGenericAsync("x", default))[0];
        Assert.Equal(98m, food.Per100.Kcal);
    }

    [Fact]
    public async Task Usda_converts_sodium_mg_to_salt_g()
    {
        var food = (await Client(StubHttpHandler.FromJson(Food("""
            {"nutrientNumber":"208","value":50},{"nutrientNumber":"307","value":400}
            """))).SearchGenericAsync("x", default))[0];
        Assert.Equal(1.0m, food.Per100.SaltG);
    }

    [Fact]
    public async Task Usda_negative_values_become_zero()
    {
        // Carbs are measured "by difference" and come back slightly below zero for some meats.
        var food = (await Client(StubHttpHandler.FromJson(Food("""
            {"nutrientNumber":"208","value":127},{"nutrientNumber":"205","value":-0.428}
            """))).SearchGenericAsync("x", default))[0];
        Assert.Equal(0m, food.Per100.CarbsG);
    }
}
