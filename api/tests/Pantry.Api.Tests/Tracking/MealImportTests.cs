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
        Assert.Equal(("Pizza Margerita", "Pizzeria Atrij, Koper"), (pizza.Name, pizza.Place));
        var owner = await InDb(db => db.Users.Where(u => u.IsOwner).Select(u => u.Id).SingleAsync());
        Assert.Equal(owner, await InDb(db => db.Meals.Where(m => m.Id == pizza.Id).Select(m => m.CreatedBy).SingleAsync()));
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
    public async Task An_everyday_dish_never_replaces_someones_own_meal_of_that_name()
    {
        (await Client.PostAsJsonAsync("/api/meals", new
        {
            name = "Pad thai s piščancem", ingredients = new[] { new { name = "Rice", quantity = 80, unit = "G" } },
        })).EnsureSuccessStatusCode();
        await Import();
        await Import();

        var padThai = await GetAsync<List<MealResponse>>("/api/meals?q=pad thai piščancem");
        Assert.Equal(["Rice"], Assert.Single(padThai).Ingredients.Select(i => i.Name));
    }

    [Fact]
    public async Task Everyday_dishes_have_both_names_and_are_found_by_either()
    {
        await Import();
        var noodles = Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=chow mein piščancem"));
        Assert.Equal(("Ocvrti rezanci s piščancem", "Chicken chow mein", null), (noodles.Name, noodles.EnglishName, noodles.Place));
        Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=ocvrti rezanci piscancem"));

        // A listed everyday dish is updated like a restaurant's.
        var file = MealImporter.ReadFile();
        var dish = file.Places.Single(p => p.Place is null).Dishes.Single(d => d.Name == noodles.Name);
        dish.Ingredients[0] = dish.Ingredients[0] with { G = 150 };
        var again = await Import(file);
        Assert.Equal((0, 1), (again.Added, again.Updated));
    }

    [Fact]
    public async Task A_dish_from_an_older_list_is_renamed_not_added_again()
    {
        // As the first list added it: no English name, the old name, not marked as listed.
        var file = MealImporter.ReadFile();
        var dish = file.Places.Single(p => p.Place is null).Dishes.Single(d => d.Name == "Ocvrt riž z jajcem");
        await Import(file with { Places = [new(null, [new(dish.OldName!, dish.Ingredients)])] });
        await InDb(db => db.Meals.ExecuteUpdateAsync(s => s.SetProperty(m => m.Listed, false)));

        var result = await Import();
        Assert.Equal(1, result.Updated);
        var rice = Assert.Single(await GetAsync<List<MealResponse>>("/api/meals?q=fried rice jajcem"));
        Assert.Equal(("Ocvrt riž z jajcem", "Egg fried rice"), (rice.Name, rice.EnglishName));
    }

    [Fact]
    public async Task Meals_can_be_browsed_by_place()
    {
        await Import();
        var places = await GetAsync<List<MealPlaceResponse>>("/api/meals/places");
        Assert.Contains(new MealPlaceResponse("Cantina Que Pasa, Ljubljana", 31), places);
        Assert.Equal(places.OrderBy(p => p.Place).Select(p => p.Place), places.Select(p => p.Place));

        var quePasa = await GetAsync<List<MealResponse>>("/api/meals?place=" + Uri.EscapeDataString("Cantina Que Pasa, Ljubljana"));
        Assert.Equal(31, quePasa.Count);
        Assert.All(quePasa, m => Assert.Equal("Cantina Que Pasa, Ljubljana", m.Place));
    }

    [Fact]
    public async Task High_protein_meals_come_most_protein_per_calorie_first()
    {
        await Import();
        var meals = await GetAsync<List<MealResponse>>("/api/meals?highProtein=true");

        Assert.All(meals, m => Assert.True(m.Macros.ProteinG >= 25 && m.Macros.ProteinG * 4 >= m.Macros.Kcal / 4, m.Name));
        Assert.Contains(meals, m => m.Name == "Piščančje prsi z rižem in brokolijem");
        Assert.DoesNotContain(meals, m => m.Name == "Pizza Margerita");
        var ratios = meals.ConvertAll(m => m.Macros.ProteinG / (m.Macros.Kcal + 1));
        Assert.Equal(ratios.OrderByDescending(r => r), ratios);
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
