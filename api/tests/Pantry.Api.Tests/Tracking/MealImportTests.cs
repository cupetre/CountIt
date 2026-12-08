using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Products;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class MealImportTests : AppTest
{
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    private Task<MealImporter.Result> Import(MealImporter.DishFile? file = null) =>
        InDb(db => new MealImporter(db, Clock).ImportAsync(file ?? MealImporter.ReadFile(), default));

    [Fact]
    public async Task The_restaurant_list_that_comes_with_the_app_imports_whole()
    {
        var file = MealImporter.ReadFile();
        var result = await Import(file);

        Assert.Equal(file.Places.Sum(p => p.Dishes.Count), result.Added);
        var meals = await InDb(db => db.Meals.AsNoTracking().ToListAsync());
        // Every ingredient is a known food, so no dish shows "at least".
        Assert.All(meals, m => Assert.False(m.Macros.Incomplete, m.Name));
        Assert.All(meals, m => Assert.InRange(m.Macros.Kcal, 100, 2600));
        Assert.All(meals, m => Assert.InRange(m.Ingredients.Count, 2, 6));
    }

    [Fact]
    public async Task Dishes_belong_to_the_owner_and_are_found_by_place()
    {
        await Import();
        var found = await GetAsync<List<MealResponse>>("/api/meals?q=atrij margerita");
        var pizza = Assert.Single(found);
        Assert.Equal(("Pizza Margerita", "Pizzeria Atrij, Koper", ApiFactory.Email), (pizza.Name, pizza.Place, pizza.AddedBy));
        Assert.Contains(pizza.Ingredients, i => i.Name == "Pizza dough");

        // The made foods join the food list in both languages.
        Assert.NotEmpty(await GetAsync<List<ProductResponse>>("/api/products/search?q=pomfri"));
    }

    [Fact]
    public async Task Running_it_again_changes_nothing_and_keeps_corrections()
    {
        await Import();
        var pizza = (await GetAsync<List<MealResponse>>("/api/meals?q=atrij margerita"))[0];
        (await Client.PutAsJsonAsync($"/api/meals/{pizza.Id}", new
        {
            name = pizza.Name, place = pizza.Place, ingredients = new[] { new { name = "Pizza dough", quantity = 250, unit = "G" } },
        })).EnsureSuccessStatusCode();

        var again = await Import();
        Assert.Equal((0, 0), (again.Added, again.Updated));
        var kept = await GetAsync<MealResponse>($"/api/meals/{pizza.Id}");
        Assert.Equal(250, Assert.Single(kept.Ingredients).Quantity);
    }

    [Fact]
    public async Task A_changed_dish_in_the_file_is_updated()
    {
        await Import();
        var file = MealImporter.ReadFile();
        var dish = file.Places[0].Dishes[0];
        dish.Ingredients[0] = dish.Ingredients[0] with { G = dish.Ingredients[0].G + 50 };

        var again = await Import(file);
        Assert.Equal((0, 1), (again.Added, again.Updated));
    }

    [Fact]
    public async Task An_everyday_dish_is_added_once_and_never_replaces_someones_own_meal()
    {
        (await Client.PostAsJsonAsync("/api/meals", new
        {
            name = "Pad thai s piščancem", ingredients = new[] { new { name = "Rice", quantity = 80, unit = "G" } },
        })).EnsureSuccessStatusCode();
        await Import();

        var padThai = await GetAsync<List<MealResponse>>("/api/meals?q=pad thai piščancem");
        Assert.Equal(["Rice"], Assert.Single(padThai).Ingredients.Select(i => i.Name));
        var noodles = Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=chow mein piščancem"));
        Assert.Null(noodles.Place);

        var file = MealImporter.ReadFile();
        var everyday = file.Places.Single(p => p.Place is null).Dishes;
        everyday[0].Ingredients[0] = everyday[0].Ingredients[0] with { G = 500 };
        var again = await Import(file);
        Assert.Equal((0, 0), (again.Added, again.Updated));
    }

    [Fact]
    public async Task An_unknown_ingredient_stops_the_import()
    {
        var file = new MealImporter.DishFile([], [new("Somewhere", [new("Mystery plate", [new("Unicorn", 100)])])]);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Import(file));
        Assert.Contains("Unicorn", error.Message);
        Assert.Equal(0, await InDb(db => db.Meals.CountAsync()));
    }

    [Fact]
    public async Task Anyone_can_say_where_a_meal_is_from()
    {
        var res = await Client.PostAsJsonAsync("/api/meals", new
        {
            name = "Burek", place = "  Pekarna Koper ", ingredients = new[] { new { name = "Flour", quantity = 100, unit = "G" } },
        });
        var meal = (await res.Content.ReadFromJsonAsync<MealResponse>(Json))!;
        Assert.Equal("Pekarna Koper", meal.Place);
        Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=pekarna"));
    }
}
