using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class MealsTests : AppTest
{
    // FixedClock: 2 December 2026, 19:00 in Ljubljana, dinner time.
    private const string Today = "2026-12-02";

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    private async Task<Guid> ProductId(string name) =>
        await InDb(db => db.Products.Where(p => p.Name == name && p.LocalName != null).Select(p => p.Id).SingleAsync());

    private Task<DaySummary> Day(string date = Today) => GetAsync<DaySummary>($"/api/days/{date}");

    /// <summary>Chicken breast 300 g (120 kcal, 22.5 g protein per 100 g) and rice 200 g (365 kcal, 7.13 g).</summary>
    private async Task<object> CurryRequest(string name = "Chicken curry with rice") => new
    {
        name,
        ingredients = new object[]
        {
            new { productId = await ProductId("Chicken breast"), quantity = 300, unit = "G" },
            new { productId = await ProductId("Rice"), quantity = 200, unit = "G" },
            new { name = "Curry sauce", quantity = 50, unit = "G" },
        },
    };

    private async Task<MealResponse> Create(HttpClient? client = null, string name = "Chicken curry with rice")
    {
        var res = await (client ?? Client).PostAsJsonAsync("/api/meals", await CurryRequest(name));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<MealResponse>(Json))!;
    }

    [Fact]
    public async Task A_meal_adds_up_its_ingredients()
    {
        var meal = await Create();
        Assert.Equal("Chicken curry with rice", meal.Name);
        Assert.Equal(["Chicken breast", "Rice", "Curry sauce"], meal.Ingredients.Select(i => i.Name));
        // 360 + 730 kcal, 67.5 + 14.26 g protein. The sauce isn't a known food, so the total is "at least".
        Assert.Equal((1090m, 81.8m, true), (decimal.Round(meal.Macros.Kcal), decimal.Round(meal.Macros.ProteinG, 1), meal.Macros.Incomplete));
        Assert.True(meal.CanDelete);
    }

    [Fact]
    public async Task Only_the_owner_is_told_who_added_or_changed_a_meal()
    {
        var meal = await Create();
        var ana = await InviteAsync("ana@example.com");
        (await ana.PutAsJsonAsync($"/api/meals/{meal.Id}", await CurryRequest("Chicken curry"))).EnsureSuccessStatusCode();

        var seen = await GetAsync<MealResponse>($"/api/meals/{meal.Id}");
        Assert.Equal((ApiFactory.Email, "ana@example.com"), (seen.AddedBy, seen.EditedBy));
        Assert.Equal(ApiFactory.Email, (await GetAsync<List<MealResponse>>("/api/meals"))[0].AddedBy);

        foreach (var url in new[] { "/api/meals", $"/api/meals/{meal.Id}" })
            Assert.DoesNotContain("@example.com", await ana.GetStringAsync(url));
    }

    [Fact]
    public async Task A_typed_ingredient_that_is_a_plain_food_gets_its_nutrition()
    {
        var res = await Client.PostAsJsonAsync("/api/meals", new
        {
            name = "Rice bowl", ingredients = new[] { new { name = "rice", quantity = 100, unit = "G" } },
        });
        var meal = (await res.Content.ReadFromJsonAsync<MealResponse>(Json))!;
        Assert.Equal(("Rice", 365m, false), (meal.Ingredients[0].Name, decimal.Round(meal.Macros.Kcal), meal.Macros.Incomplete));
    }

    [Fact]
    public async Task Everyone_shares_the_meals_and_can_search_them()
    {
        await Create();
        var ana = await InviteAsync("ana@example.com");
        await Create(ana, "Tuna pasta");

        var all = await GetAsync<List<MealResponse>>("/api/meals");
        Assert.Equal(2, all.Count);
        Assert.Equal("Tuna pasta", Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=tuna")).Name);
        // Ingredients count too.
        Assert.Equal(2, (await GetAsync<List<MealResponse>>("/api/meals?q=chicken")).Count);
        Assert.Empty(await GetAsync<List<MealResponse>>("/api/meals?q=pizza"));
    }

    [Fact]
    public async Task Logging_a_meal_adds_it_to_the_day_in_portions()
    {
        var meal = await Create();
        var res = await Client.PostAsJsonAsync($"/api/meals/{meal.Id}/log", new { date = "2026-12-01", mealType = "Lunch", portions = 0.5 });
        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);

        var entry = Assert.Single((await Day("2026-12-01")).Entries);
        Assert.Equal(("Chicken curry with rice", MealType.Lunch, 0.5m), (entry.Name, entry.MealType, entry.Quantity));
        Assert.Equal(545m, decimal.Round(entry.Macros.Kcal));
    }

    [Fact]
    public async Task Logging_without_details_is_one_portion_now()
    {
        var meal = await Create();
        (await Client.PostAsJsonAsync($"/api/meals/{meal.Id}/log", new { })).EnsureSuccessStatusCode();
        var entry = Assert.Single((await Day()).Entries);
        Assert.Equal((MealType.Dinner, 1m), (entry.MealType, entry.Quantity));
    }

    [Fact]
    public async Task Meals_you_have_had_come_first()
    {
        await Create(name: "Apple chicken");
        var curry = await Create(name: "Zucchini chicken");
        (await Client.PostAsJsonAsync($"/api/meals/{curry.Id}/log", new { })).EnsureSuccessStatusCode();

        var list = await GetAsync<List<MealResponse>>("/api/meals");
        Assert.Equal(("Zucchini chicken", 1), (list[0].Name, list[0].TimesYouHadIt));
    }

    [Fact]
    public async Task Anyone_can_correct_a_meal()
    {
        var meal = await Create();
        var ana = await InviteAsync("ana@example.com");
        var res = await ana.PutAsJsonAsync($"/api/meals/{meal.Id}", new
        {
            name = "Chicken curry",
            ingredients = new[] { new { productId = await ProductId("Chicken breast"), quantity = 200, unit = "G" } },
        });
        res.EnsureSuccessStatusCode();

        var changed = await GetAsync<MealResponse>($"/api/meals/{meal.Id}");
        Assert.Equal(("Chicken curry", 240m), (changed.Name, decimal.Round(changed.Macros.Kcal)));
        // Kept to itself, so a newer dish list doesn't undo the correction.
        Assert.NotNull(await InDb(db => db.Meals.Where(m => m.Id == meal.Id).Select(m => m.EditedBy).SingleAsync()));
    }

    [Fact]
    public async Task Only_whoever_added_a_meal_or_the_owner_can_delete_it()
    {
        var ana = await InviteAsync("ana@example.com");
        var bo = await InviteAsync("bo@example.com");
        var anas = await Create(ana, "Ana's soup");

        Assert.Equal(HttpStatusCode.Forbidden, (await bo.DeleteAsync($"/api/meals/{anas.Id}")).StatusCode);
        Assert.False((await bo.GetFromJsonAsync<MealResponse>($"/api/meals/{anas.Id}", Json))!.CanDelete);
        Assert.True((await GetAsync<MealResponse>($"/api/meals/{anas.Id}")).CanDelete); // the owner
        Assert.Equal(HttpStatusCode.NoContent, (await ana.DeleteAsync($"/api/meals/{anas.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/meals/{anas.Id}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_meal_keeps_what_was_logged()
    {
        var meal = await Create();
        (await Client.PostAsJsonAsync($"/api/meals/{meal.Id}/log", new { })).EnsureSuccessStatusCode();
        (await Client.DeleteAsync($"/api/meals/{meal.Id}")).EnsureSuccessStatusCode();
        Assert.Single((await Day()).Entries);
    }

    [Theory]
    [InlineData("""{"name":" ","ingredients":[{"name":"Rice","quantity":100,"unit":"G"}]}""")]
    [InlineData("""{"name":"Nothing in it","ingredients":[]}""")]
    [InlineData("""{"name":"Bad amount","ingredients":[{"name":"Rice","quantity":0,"unit":"G"}]}""")]
    [InlineData("""{"name":"No name","ingredients":[{"name":" ","quantity":10,"unit":"G"}]}""")]
    public async Task Impossible_meals_are_explained(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync("/api/meals",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).StatusCode);

    [Fact]
    public async Task Unknown_product_is_explained() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/meals", new
        {
            name = "Ghost", ingredients = new[] { new { productId = Guid.NewGuid(), quantity = 10, unit = "G" } },
        })).StatusCode);

    [Fact]
    public async Task A_meal_can_be_a_favorite_and_logged_from_there()
    {
        var meal = await Create();
        (await Client.PostAsync($"/api/meals/{meal.Id}/favorite", null)).EnsureSuccessStatusCode();
        (await Client.PostAsync($"/api/meals/{meal.Id}/favorite", null)).EnsureSuccessStatusCode(); // twice is once
        Assert.NotNull((await GetAsync<MealResponse>($"/api/meals/{meal.Id}")).FavoriteId);

        var favorite = Assert.Single(await GetAsync<List<FavoriteResponse>>("/api/favorites"));
        Assert.Equal(("Chicken curry with rice", FavoriteKind.Meal, 1090m), (favorite.Name, favorite.Kind, decimal.Round(favorite.Macros.Kcal)));

        (await Client.PostAsync($"/api/favorites/{favorite.Id}/log?mealType=Lunch", null)).EnsureSuccessStatusCode();
        var entry = Assert.Single((await Day()).Entries);
        Assert.Equal(("Chicken curry with rice", 1m), (entry.Name, entry.Quantity));

        (await Client.DeleteAsync($"/api/meals/{meal.Id}/favorite")).EnsureSuccessStatusCode();
        Assert.Empty(await GetAsync<List<FavoriteResponse>>("/api/favorites"));
    }

    [Fact]
    public async Task Favorite_follows_corrections_to_the_meal()
    {
        var meal = await Create();
        (await Client.PostAsync($"/api/meals/{meal.Id}/favorite", null)).EnsureSuccessStatusCode();
        (await Client.PutAsJsonAsync($"/api/meals/{meal.Id}", new
        {
            name = "Lighter curry",
            ingredients = new[] { new { productId = await ProductId("Chicken breast"), quantity = 200, unit = "G" } },
        })).EnsureSuccessStatusCode();

        var favorite = Assert.Single(await GetAsync<List<FavoriteResponse>>("/api/favorites"));
        Assert.Equal(("Lighter curry", 240m), (favorite.Name, decimal.Round(favorite.Macros.Kcal)));
    }

    [Fact]
    public async Task What_you_ate_at_a_meal_can_be_saved_as_a_shared_meal()
    {
        (await Client.PostAsJsonAsync("/api/food-log", new { mealType = "Lunch", items = new object[] {
            new { productId = await ProductId("Chicken breast"), quantity = 150m, unit = "G" },
            new { productId = await ProductId("Rice"), quantity = 80m, unit = "G" } } })).EnsureSuccessStatusCode();

        var res = await Client.PostAsJsonAsync("/api/meals/from-day", new { name = "Chicken rice", date = Today, mealType = "Lunch" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var meal = (await res.Content.ReadFromJsonAsync<MealResponse>(Json))!;
        Assert.Equal((2, 472m), (meal.Ingredients.Count, decimal.Round(meal.Macros.Kcal))); // 180 + 292
        Assert.NotNull(meal.FavoriteId);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PostAsJsonAsync("/api/meals/from-day", new { name = "Empty", date = Today, mealType = "Breakfast" })).StatusCode);
    }
}
