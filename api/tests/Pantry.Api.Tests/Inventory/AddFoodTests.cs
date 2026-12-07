using System.Net;
using System.Net.Http.Json;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Inventory;

public class AddFoodTests : AppTest
{
    private async Task<InventoryDetailResponse> Add(object food)
    {
        var res = await Client.PostAsJsonAsync("/api/inventory", food);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await GetAsync<InventoryDetailResponse>(res.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Name_and_amount_are_enough()
    {
        var food = await Add(new { name = "  Ajvar ", quantity = 350 });

        Assert.Equal(("Ajvar", 350m, Unit.G), (food.Item.Name, food.Item.QuantityLeft, food.Item.Unit));
        // Nothing is known about it, so the careful guess: fridge, 7 days.
        Assert.Equal((StorageLocation.Fridge, 7), (food.Item.Location, food.Item.DaysLeft));
        Assert.Null(food.Product.Per100);
        Assert.True(food.PerPack.Incomplete);
    }

    [Fact]
    public async Task Kind_of_food_decides_place_and_expiry()
    {
        var food = await Add(new { name = "Piščanec", quantity = 500, category = "Poultry" });
        Assert.Equal((StorageLocation.Fridge, 2), (food.Item.Location, food.Item.DaysLeft));
    }

    [Fact]
    public async Task All_details_are_kept()
    {
        var food = await Add(new
        {
            name = "Burek", quantity = 2, unit = "Pcs", location = "Freezer", category = "Bread", labelExpiry = "2027-01-15",
            price = 5, gramsPerPiece = 250, per100 = new { kcal = 300, proteinG = 10, carbsG = 25, fatG = 18 },
        });
        Assert.Equal((StorageLocation.Freezer, new DateOnly(2027, 1, 15), ExpirySource.Label),
            (food.Item.Location, food.Item.ExpiresOn, food.Item.ExpirySource));
        Assert.Equal((50m, 10m), (food.PerPack.ProteinG, food.ProteinPerEuro));
    }

    [Fact]
    public async Task Same_name_again_is_the_same_product_and_keeps_its_details()
    {
        var first = await Add(new { name = "Ajvar", quantity = 350, category = "Condiments" });
        var second = await Add(new { name = "ajvar", quantity = 700 });
        Assert.Equal(first.Product.Id, second.Product.Id);
        Assert.Equal((FoodCategory.Condiments, 2), (second.Product.Category, second.Purchases.Count));
    }

    [Fact]
    public async Task Details_can_be_filled_in_later()
    {
        await Add(new { name = "Ajvar", quantity = 350, category = "Condiments" });
        var food = await Add(new { name = "Ajvar", quantity = 350, per100 = new { kcal = 90, proteinG = 1, carbsG = 8, fatG = 6 } });
        Assert.Equal((FoodCategory.Condiments, 90m), (food.Product.Category, food.Product.Per100!.Kcal));
    }

    [Fact]
    public async Task Name_known_from_a_receipt_brings_its_nutrition()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        var food = await Add(new { name = "chicken breast", quantity = 300 });
        Assert.Equal(chicken.ProductId, food.Product.Id);
    }

    [Fact]
    public async Task Details_given_correct_the_shared_product_for_everyone()
    {
        await StockUpAsync();
        var food = await Add(new { name = "Chicken breast", quantity = 300, per100 = new { kcal = 105, proteinG = 23, carbsG = 0, fatG = 1 } });
        Assert.Equal(105m, food.Product.Per100!.Kcal);
        Assert.Single((await GetAsync<List<InventoryItemResponse>>("/api/inventory"))
            .Where(i => i.Name == "Chicken breast").Select(i => i.ProductId).Distinct());
    }

    [Theory]
    [InlineData("""{"quantity":1}""")]
    [InlineData("""{"name":"  ","quantity":1}""")]
    [InlineData("""{"name":"Rice"}""")]
    [InlineData("""{"name":"Rice","quantity":-1}""")]
    [InlineData("""{"name":"Rice","quantity":99999999999}""")]
    [InlineData("""{"name":"Rice","quantity":1,"price":-2}""")]
    [InlineData("""{"name":"Rice","quantity":1,"gramsPerPiece":0}""")]
    [InlineData("""{"name":"Rice","quantity":1,"per100":{"kcal":100,"proteinG":500,"carbsG":0,"fatG":0}}""")]
    public async Task Impossible_input_is_explained(string json)
    {
        var res = await Client.PostAsync("/api/inventory", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("errors", await res.Content.ReadAsStringAsync());
    }
}
