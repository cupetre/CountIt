using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Common;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Products;

public class PlainFoodsTests : AppTest
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    [Theory]
    [InlineData("banan", "Banana")]
    [InlineData("piščančje prsi", "Chicken breast")]
    [InlineData("jabolko", "Apple")]
    [InlineData("riz", "Rice")]
    public async Task Found_by_english_or_slovenian_name(string typed, string name)
    {
        var found = await GetAsync<List<ProductResponse>>($"/api/products/search?q={Uri.EscapeDataString(typed)}");
        Assert.Equal(name, found[0].Name);
        Assert.NotNull(found[0].Per100);
    }

    [Fact]
    public async Task A_correction_made_in_the_app_survives_the_next_seeding()
    {
        (await Client.PostAsJsonAsync("/api/inventory", new
        {
            name = "banana", quantity = 2, unit = "Pcs", per100 = new { kcal = 95, proteinG = 1, carbsG = 22, fatG = 0.3 },
        })).EnsureSuccessStatusCode();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });

        var banana = await InDb(db => db.Products.SingleAsync(p => p.Name == "Banana"));
        Assert.Equal((95m, NutritionSource.Usda), (banana.Per100!.Kcal, banana.Source));
    }

    [Theory]
    [InlineData("banana")]
    [InlineData("Jabolko")]
    public async Task Typing_the_exact_name_is_enough_to_get_nutrition(string name)
    {
        (await Client.PostAsJsonAsync("/api/inventory", new { name, quantity = 2, unit = "Pcs" })).EnsureSuccessStatusCode();
        var item = Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory"));
        var detail = await GetAsync<InventoryDetailResponse>($"/api/inventory/{item.Id}");
        Assert.Equal(FoodCategory.Fruit, item.Category);
        Assert.False(detail.PerPack.Incomplete); // the weight of one piece is known too
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        var before = await InDb(db => db.Products.CountAsync());
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
        Assert.Equal((before, true), (await InDb(db => db.Products.CountAsync()), before > 150));
    }

    [Fact]
    public async Task Receipt_uses_plain_foods_without_usda()
    {
        Usda.Result = null;
        var receipt = await ScanAsync();
        Assert.Equal(("Chicken breast", MatchSource.Usda), (receipt.Lines[0].ProductName, receipt.Lines[0].MatchSource));
    }

    [Theory]
    [InlineData("Belo zelje", "white cabbage", FoodCategory.LeafyVeg, "Cabbage")]
    [InlineData("Smetana za kuhanje", "cooking cream", FoodCategory.Dairy, null)]
    public async Task Receipt_line_finds_a_plain_food_by_its_slovenian_name(string local, string english, FoodCategory kind, string? expected)
    {
        Usda.Result = null;
        var line = new ParsedLine(local.ToUpperInvariant(), 1, Unit.Pcs, 1, true, local, english, kind, null, null, 0.9);
        var name = await InDb(async db =>
        {
            var match = await new ProductResolver(db, Off, Usda).ResolveAsync(
                await db.Users.Select(u => u.Id).SingleAsync(), "Lidl", line, default);
            return match.Source == MatchSource.Usda ? (await db.Products.FindAsync(match.ProductId))!.Name : null;
        });
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("Chicken breast", "chicken breast raw", true)]
    [InlineData("Eggs", "egg whole raw", true)]
    [InlineData("Ground beef", "beef ground raw", true)]
    [InlineData("Milk", "almond milk unsweetened", false)]
    [InlineData("Chicken breast", "chicken soup", false)]
    public void Plain_food_must_fit_the_guess(string name, string guess, bool fits) =>
        Assert.Equal(fits, FoodNames.Fits(name, guess));
}
