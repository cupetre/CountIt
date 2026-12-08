using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class FavoritesTests : AppTest
{
    // FixedClock: 2 December 2026, 19:00 in Ljubljana.
    private const string Today = "2026-12-02";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    private Task<DaySummary> Day(string date = Today) => GetAsync<DaySummary>($"/api/days/{date}");

    private async Task<Guid> ProductId(string name) =>
        await InDb(db => db.Products.Where(p => p.Name == name && p.LocalName != null).Select(p => p.Id).SingleAsync());

    private async Task Log(object request) => (await Client.PostAsJsonAsync("/api/food-log", request)).EnsureSuccessStatusCode();

    private Task<List<FavoriteResponse>> Favorites(string query = "") => GetAsync<List<FavoriteResponse>>("/api/favorites" + query);

    private async Task<FavoriteResponse> SaveFood(object request)
    {
        var res = await Client.PostAsJsonAsync("/api/favorites/food", request);
        res.EnsureSuccessStatusCode();
        return (await res.Content.ReadFromJsonAsync<FavoriteResponse>(Json))!;
    }

    [Fact]
    public async Task Meal_is_saved_from_a_day_and_logged_with_one_tap()
    {
        await Log(new { mealType = "Breakfast", items = new[] {
            new { productId = await ProductId("Oats"), quantity = 80m, unit = "G" },
            new { productId = await ProductId("Banana"), quantity = 1m, unit = "Pcs" } } });
        (await Client.PostAsJsonAsync("/api/favorites/meal", new { name = "My oats", date = Today, mealType = "Breakfast" }))
            .EnsureSuccessStatusCode();
        var meal = Assert.Single(await Favorites());
        Assert.Equal(("My oats", FavoriteKind.Meal, 2), (meal.Name, meal.Kind, meal.Items.Count));
        Assert.True(meal.Macros.Kcal > 0);

        Clock.UtcNow = Clock.UtcNow.AddDays(1);
        (await Client.PostAsync($"/api/favorites/{meal.Id}/log?mealType=Breakfast", null)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Day("2026-12-03")).Entries.Count);
    }

    [Fact]
    public async Task Meal_takes_food_from_the_inventory_when_you_have_it()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        await Log(new { mealType = "Lunch", items = new[] { new { inventoryItemId = chicken.Id, quantity = 200 } } });
        (await Client.PostAsJsonAsync("/api/favorites/meal", new { name = "Chicken", date = Today, mealType = "Lunch" })).EnsureSuccessStatusCode();
        var meal = Assert.Single(await Favorites());

        (await Client.PostAsync($"/api/favorites/{meal.Id}/log?mealType=Lunch", null)).EnsureSuccessStatusCode();
        Assert.Equal(134m, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.QuantityLeft).SingleAsync()));
    }

    [Fact]
    public async Task A_meal_with_nothing_logged_is_explained() =>
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PostAsJsonAsync("/api/favorites/meal", new { name = "Empty", date = Today, mealType = "Lunch" })).StatusCode);

    [Fact]
    public async Task Food_from_a_log_entry_keeps_its_amount_and_goes_to_the_day_you_pick()
    {
        await Log(new { mealType = "Snack", items = new[] { new { productId = await ProductId("Banana"), quantity = 2m, unit = "Pcs" } } });
        var entry = Assert.Single((await Day()).Entries);

        var banana = await SaveFood(new { entryId = entry.Id });
        Assert.Equal(("Banana", FavoriteKind.Food), (banana.Name, banana.Kind));
        Assert.Equal((2m, Unit.Pcs), (banana.Items[0].Quantity, banana.Items[0].Unit));
        Assert.Equal(210m, decimal.Round(banana.Macros.Kcal)); // two 118 g bananas at 89 kcal per 100 g

        (await Client.PostAsync($"/api/favorites/{banana.Id}/log?date=2026-12-01&mealType=Breakfast", null)).EnsureSuccessStatusCode();
        Assert.Equal(MealType.Breakfast, Assert.Single((await Day("2026-12-01")).Entries).MealType);
    }

    [Fact]
    public async Task Saving_the_same_food_again_changes_its_amount_instead_of_adding_another()
    {
        var oats = await ProductId("Oats");
        await SaveFood(new { productId = oats, quantity = 80m, unit = "G" });
        var again = await SaveFood(new { productId = oats, quantity = 60m, unit = "G" });

        var favorite = Assert.Single(await Favorites());
        Assert.Equal((again.Id, 60m), (favorite.Id, favorite.Items[0].Quantity));
    }

    [Fact]
    public async Task Meals_and_foods_can_be_shown_apart()
    {
        await Log(new { mealType = "Lunch", items = new[] { new { productId = await ProductId("Banana"), quantity = 1m, unit = "Pcs" } } });
        (await Client.PostAsJsonAsync("/api/favorites/meal", new { name = "Lunch box", date = Today, mealType = "Lunch" })).EnsureSuccessStatusCode();
        await SaveFood(new { productId = await ProductId("Oats"), quantity = 80m, unit = "G" });

        Assert.Equal(2, (await Favorites()).Count);
        Assert.Equal("Oats", Assert.Single(await Favorites("?kind=Food")).Name);
        Assert.Equal("Lunch box", Assert.Single(await Favorites("?kind=Meal")).Name);
    }

    [Fact]
    public async Task Food_you_never_logged_needs_an_amount_and_a_real_product()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/favorites/food", new { productId = await ProductId("Oats") })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Client.PostAsJsonAsync("/api/favorites/food", new { productId = Guid.NewGuid(), quantity = 1, unit = "G" })).StatusCode);
    }

    [Fact]
    public async Task Favorites_are_your_own_and_can_be_removed()
    {
        var oats = await SaveFood(new { productId = await ProductId("Oats"), quantity = 80m, unit = "G" });
        var ana = await InviteAsync("ana@example.com");
        Assert.Empty((await ana.GetFromJsonAsync<List<FavoriteResponse>>("/api/favorites", Json))!);
        Assert.Equal(HttpStatusCode.NotFound, (await ana.PostAsync($"/api/favorites/{oats.Id}/log", null)).StatusCode);
        (await ana.DeleteAsync($"/api/favorites/{oats.Id}")).EnsureSuccessStatusCode();
        Assert.Single(await Favorites());

        Assert.Equal(HttpStatusCode.NoContent, (await Client.DeleteAsync($"/api/favorites/{oats.Id}")).StatusCode);
        Assert.Empty(await Favorites());
    }

    [Fact]
    public async Task Pantry_item_says_whether_its_food_is_a_favorite()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        Assert.Null((await GetAsync<InventoryDetailResponse>($"/api/inventory/{chicken.Id}")).FavoriteId);

        var favorite = await SaveFood(new { productId = chicken.ProductId, quantity = 150m, unit = "G" });
        Assert.Equal(favorite.Id, (await GetAsync<InventoryDetailResponse>($"/api/inventory/{chicken.Id}")).FavoriteId);
    }
}
