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
        var day = await Day(); // Wednesday is a rest day: 2598 kcal. Two 118 g bananas at 89 kcal per 100 g = 210 kcal.
        Assert.Equal((false, 2598, 210m, 2388m), (day.IsTrainingDay, day.Target!.Kcal, decimal.Round(day.Eaten.Kcal), decimal.Round(day.Remaining!.Kcal)));
    }

    [Fact]
    public async Task Usual_meal_is_saved_from_a_day_and_logged_with_one_tap()
    {
        await Log(new { mealType = "Breakfast", items = new[] {
            new { productId = await ProductId("Oats"), quantity = 80m, unit = "G" },
            new { productId = await ProductId("Banana"), quantity = 1m, unit = "Pcs" } } });
        var saved = await Client.PostAsJsonAsync("/api/meal-templates", new { name = "My oats", date = Today, mealType = "Breakfast" });
        saved.EnsureSuccessStatusCode();
        var template = Assert.Single(await GetAsync<List<MealTemplateResponse>>("/api/meal-templates"));
        Assert.Equal(("My oats", 2), (template.Name, template.Items.Count));

        Clock.UtcNow = Clock.UtcNow.AddDays(1);
        (await Client.PostAsync($"/api/meal-templates/{template.Id}/log?mealType=Breakfast", null)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Day("2026-12-03")).Entries.Count);
    }

    [Fact]
    public async Task Usual_meal_takes_food_from_the_inventory_when_you_have_it()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast");
        await Log(new { mealType = "Lunch", items = new[] { new { inventoryItemId = chicken.Id, quantity = 200 } } });
        (await Client.PostAsJsonAsync("/api/meal-templates", new { name = "Chicken", date = Today, mealType = "Lunch" })).EnsureSuccessStatusCode();
        var template = Assert.Single(await GetAsync<List<MealTemplateResponse>>("/api/meal-templates"));

        (await Client.PostAsync($"/api/meal-templates/{template.Id}/log?mealType=Lunch", null)).EnsureSuccessStatusCode();
        Assert.Equal(134m, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.QuantityLeft).SingleAsync()));
    }

    [Fact]
    public async Task Nothing_to_log_is_explained() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/food-log", new { items = Array.Empty<object>() })).StatusCode);

    private async Task SetUpTargets()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Maintain",
            trainingDays = new[] { "Monday", "Tuesday", "Thursday", "Friday" },
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync("/api/body-metrics", new { date = Today, weightKg = 80 })).EnsureSuccessStatusCode();
    }
}
