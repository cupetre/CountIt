using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class FoodLogTests : AppTest
{
    // FixedClock: 2 December 2026, 18:00 UTC = 19:00 in Ljubljana, dinner time.
    private const string Today = "2026-12-02";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    private Task<DaySummary> Day(string date = Today) => GetAsync<DaySummary>($"/api/days/{date}");

    private async Task<Guid> ProductId(string name) =>
        await InDb(db => db.Products.Where(p => p.Name == name && p.LocalName != null).Select(p => p.Id).SingleAsync());

    private async Task Log(object request) =>
        (await Client.PostAsJsonAsync("/api/food-log", request)).EnsureSuccessStatusCode();

    [Fact]
    public async Task Ate_it_from_the_inventory_lands_in_the_log()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast"); // matches the plain food: 120 kcal and 22.5 g protein per 100 g
        (await Client.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 200, kind = "Eaten" })).EnsureSuccessStatusCode();

        var day = await Day();
        var entry = Assert.Single(day.Entries);
        Assert.Equal((MealType.Dinner, "Chicken breast", 240m, 45m), (entry.MealType, entry.Name, entry.Macros.Kcal, entry.Macros.ProteinG));
        Assert.Equal(240m, day.Eaten.Kcal);
    }

    [Fact]
    public async Task Throwing_out_is_not_eating()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        (await Client.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 534, kind = "Wasted" })).EnsureSuccessStatusCode();
        Assert.Empty((await Day()).Entries);
    }

    [Fact]
    public async Task Logging_more_than_left_counts_full_quantity_in_macros()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast"); // 534 g left
        await Log(new { mealType = "Lunch", items = new[] { new { inventoryItemId = chicken.Id, quantity = 600 } } });
        Assert.Equal(720m, (await Day()).Eaten.Kcal);
        Assert.Equal(InventoryStatus.Finished, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.Status).SingleAsync()));
    }

    [Fact]
    public async Task Meal_logged_at_0030_local_counts_for_that_local_date()
    {
        Clock.UtcNow = new DateTimeOffset(2026, 12, 2, 23, 30, 0, TimeSpan.Zero); // 00:30 on 3 December in Ljubljana
        await Log(new { items = new[] { new { productId = await ProductId("Banana"), quantity = 1, unit = "Pcs" } } });
        Assert.Empty((await Day("2026-12-02")).Entries);
        Assert.Equal(MealType.Snack, Assert.Single((await Day("2026-12-03")).Entries).MealType);
    }

    [Fact]
    public async Task Removing_an_entry_from_the_inventory_puts_the_food_back()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        await Log(new { mealType = "Lunch", items = new[] { new { inventoryItemId = chicken.Id, quantity = 200 } } });
        var entry = Assert.Single((await Day()).Entries);

        (await Client.DeleteAsync($"/api/food-log/{entry.Id}")).EnsureSuccessStatusCode();

        Assert.Empty((await Day()).Entries);
        Assert.Equal(534m, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.QuantityLeft).SingleAsync()));
    }

    [Fact]
    public async Task Changing_the_amount_changes_the_nutrition_and_the_meal_can_move()
    {
        await Log(new { mealType = "Lunch", items = new[] { new { productId = await ProductId("Chicken breast"), quantity = 200, unit = "G" } } });
        var entry = Assert.Single((await Day()).Entries);

        (await Client.PatchAsJsonAsync($"/api/food-log/{entry.Id}", new { quantity = 300, mealType = "Dinner" })).EnsureSuccessStatusCode();

        var edited = Assert.Single((await Day()).Entries);
        Assert.Equal((300m, MealType.Dinner, 360m), (edited.Quantity, edited.MealType, edited.Macros.Kcal));
    }

    [Fact]
    public async Task Food_from_the_pantry_can_move_meal_but_not_change_amount()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        await Log(new { mealType = "Lunch", items = new[] { new { inventoryItemId = chicken.Id, quantity = 200 } } });
        var entry = Assert.Single((await Day()).Entries);

        Assert.Equal(HttpStatusCode.Conflict, (await Client.PatchAsJsonAsync($"/api/food-log/{entry.Id}", new { quantity = 100 })).StatusCode);
        (await Client.PatchAsJsonAsync($"/api/food-log/{entry.Id}", new { mealType = "Snack" })).EnsureSuccessStatusCode();
        Assert.Equal((200m, MealType.Snack), (Assert.Single((await Day()).Entries) is var e ? (e.Quantity, e.MealType) : default));
    }

    [Fact]
    public async Task Editing_needs_an_amount_above_zero_and_your_own_entry()
    {
        await Log(new { items = new[] { new { name = "Something", quantity = 1, unit = "Pcs" } } });
        var entry = Assert.Single((await Day()).Entries);
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PatchAsJsonAsync($"/api/food-log/{entry.Id}", new { quantity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.PatchAsJsonAsync($"/api/food-log/{Guid.NewGuid()}", new { quantity = 2 })).StatusCode);
    }

    [Fact]
    public async Task Undoing_ate_it_removes_the_entry_too()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        var eaten = await (await Client.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 200, kind = "Eaten" }))
            .Content.ReadFromJsonAsync<ConsumeResult>(Json);
        (await Client.DeleteAsync($"/api/inventory/eaten/{eaten!.EventId}")).EnsureSuccessStatusCode();
        Assert.Empty((await Day()).Entries);
    }

    [Fact]
    public async Task Typed_meal_is_read_into_foods_with_amounts()
    {
        var preview = await (await Client.PostAsJsonAsync("/api/food-log/preview", new { text = "2 eggs, 200 g chicken breast and 1 banana\nsomething odd" }))
            .Content.ReadFromJsonAsync<List<PreviewItem>>(Json);

        Assert.Equal(["Eggs", "Chicken breast", "Banana", null], preview!.Select(p => p.FoodName));
        Assert.Equal((2m, Pantry.Api.Common.Unit.Pcs), (preview![0].Quantity, preview[0].Unit));
        Assert.Equal(143m, preview[0].Macros.Kcal);      // two 50 g eggs at 143 kcal per 100 g
        Assert.True(preview[3].Macros.Incomplete);
    }

    [Fact]
    public async Task Typed_food_you_have_at_home_comes_from_the_inventory()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        var preview = await (await Client.PostAsJsonAsync("/api/food-log/preview", new { text = "150 g chicken breast" }))
            .Content.ReadFromJsonAsync<List<PreviewItem>>(Json);
        Assert.Equal(chicken.Id, preview!.Single().InventoryItemId);
    }

    [Fact]
    public async Task Summary_remaining_is_target_minus_eaten()
    {
        await SetUpTargets();
        await Log(new { items = new[] { new { productId = await ProductId("Banana"), quantity = 2, unit = "Pcs" } } });
        var day = await Day(); // Not marked as a gym day, so a rest day: 2686 kcal. Two 118 g bananas at 89 kcal per 100 g = 210 kcal.
        Assert.Equal((false, 2686, 210m, 2476m), (day.IsTrainingDay, day.Target!.Kcal, decimal.Round(day.Eaten.Kcal), decimal.Round(day.Remaining!.Kcal)));
    }

    [Fact]
    public async Task Nothing_to_log_is_explained() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/food-log", new { items = Array.Empty<object>() })).StatusCode);

    private async Task SetUpTargets()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Maintain",
            gymFrequency = "About3",
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync("/api/body-metrics", new { date = Today, weightKg = 80 })).EnsureSuccessStatusCode();
    }
}
