using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Auth;

/// <summary>Everyone shares one food list. Everything else is each person's own.</summary>
public class SharingTests : AppTest
{
    [Fact]
    public async Task Food_someone_adds_is_there_for_everyone_and_anyone_can_correct_it()
    {
        (await Client.PostAsJsonAsync("/api/inventory", new { name = "Domači ajvar", quantity = 350, barcode = "3830001234567" }))
            .EnsureSuccessStatusCode();
        var owner = Client;
        var ana = await InviteAsync("ana@example.com");

        var found = await ana.GetFromJsonAsync<List<ProductResponse>>("/api/products/search?q=ajvar", Json);
        var ajvar = Assert.Single(found!, p => p.Name == "Domači ajvar");
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync("/api/products/barcode/3830001234567")).StatusCode);

        // Ana typing the same name gets the same food, and her numbers fix it for the owner too.
        ActAs(ana);
        (await ana.PostAsJsonAsync("/api/inventory", new
        {
            name = "domači ajvar", quantity = 700, per100 = new { kcal = 90, proteinG = 1, carbsG = 8, fatG = 6 },
        })).EnsureSuccessStatusCode();
        var hers = Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory"));
        Assert.Equal(ajvar.Id, hers.ProductId);

        var seenByOwner = await owner.GetFromJsonAsync<ProductResponse>($"/api/products/{ajvar.Id}", Json);
        Assert.Equal(90m, seenByOwner!.Per100!.Kcal);
    }

    [Fact]
    public async Task A_receipt_name_one_person_confirms_is_known_to_everyone_at_that_shop()
    {
        var first = await ScanAsync();
        (await Client.PutAsJsonAsync($"/api/receipts/{first.Id}/lines/{first.Lines[0].Id}", new { })).EnsureSuccessStatusCode();
        (await Client.PostAsync($"/api/receipts/{first.Id}/commit", null)).EnsureSuccessStatusCode();

        ActAs(await InviteAsync("ana@example.com"));
        var hers = await ScanAsync();
        Assert.Equal(MatchSource.Alias, hers.Lines[0].MatchSource);
        Assert.Equal(first.Lines[0].ProductId, hers.Lines[0].ProductId);
    }

    [Fact]
    public async Task Pantry_receipts_recipes_meals_profile_and_weight_stay_private()
    {
        var items = await StockUpAsync();
        var receipt = (await GetAsync<List<ReceiptSummary>>("/api/receipts")).First();
        var recipe = await Client.PostAsJsonAsync("/api/recipes",
            new { title = "Oats", servings = 1, ingredients = new[] { "50 g oats" }, steps = new[] { "Cook." } });
        recipe.EnsureSuccessStatusCode();
        var chicken = items.Single(i => i.Name == "Chicken breast");
        (await Client.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 100, kind = "Eaten" })).EnsureSuccessStatusCode();
        Assert.Contains("Chicken", await Client.GetStringAsync("/api/days/2026-12-02"));
        (await Client.PostAsJsonAsync("/api/body-metrics", new { date = "2026-12-02", weightKg = 80 })).EnsureSuccessStatusCode();

        var ana = await InviteAsync("ana@example.com");
        Assert.Empty((await ana.GetFromJsonAsync<List<InventoryItemResponse>>("/api/inventory", Json))!);
        Assert.Empty((await ana.GetFromJsonAsync<List<ReceiptSummary>>("/api/receipts", Json))!);
        Assert.Empty((await ana.GetFromJsonAsync<List<object>>("/api/recipes", Json))!);
        Assert.Empty((await ana.GetFromJsonAsync<List<object>>("/api/body-metrics?from=2026-11-01&to=2026-12-31", Json))!);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.GetAsync($"/api/inventory/{chicken.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.GetAsync($"/api/receipts/{receipt.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.GetAsync(recipe.Headers.Location)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.GetAsync("/api/profile")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK,
            (await ana.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 10, kind = "Eaten" })).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await ana.PatchAsJsonAsync($"/api/inventory/{chicken.Id}/food", new { name = "Mine now" })).StatusCode);

        Assert.DoesNotContain("Chicken", await ana.GetStringAsync("/api/days/2026-12-02"));
        Assert.Equal(434m, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.QuantityLeft).SingleAsync()));
    }
}
