using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Pantry.Api.Products;
using Pantry.Api.Recipes;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Recipes;

public class RecipeEndpointTests : AppTest
{
    private static readonly object Pancakes = new
    {
        title = "Palačinke", servings = 2, minutes = 30, ingredients = new[] { "200 g moke", "2 jajci", "5 g unicorn dust", "1 ščepec soli" },
        steps = new[] { "Zmešaj.", "Speci." },
    };

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });
    }

    private async Task<RecipeResponse> Create(object recipe)
    {
        var res = await Client.PostAsJsonAsync("/api/recipes", recipe);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return await GetAsync<RecipeResponse>(res.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Shows_nutrition_per_serving()
    {
        var recipe = await Create(Pancakes);
        // 200 g flour (364 kcal per 100 g) and 2 eggs of 50 g (143 kcal per 100 g), for 2 people.
        Assert.Equal(435.5m, recipe.PerServing.Kcal);
        Assert.True(recipe.PerServing.Incomplete); // nobody knows unicorn dust, as it has no match
    }

    [Fact]
    public async Task A_spoon_of_spice_does_not_make_nutrition_incomplete()
    {
        var recipe = await Create(new { title = "Rice", servings = 1, ingredients = new[] { "100 g rice", "1 tsp cumin" } });
        Assert.False(recipe.PerServing.Incomplete);
    }

    [Fact]
    public async Task Shows_which_ingredients_are_at_home()
    {
        (await Client.PostAsJsonAsync("/api/inventory", new { name = "Jajca", quantity = 10, unit = "Pcs" })).EnsureSuccessStatusCode();
        var recipe = await Create(Pancakes);
        Assert.Equal([null, "Eggs", null, null], recipe.Ingredients.Select(i => i.AtHome));

        var listed = Assert.Single(await GetAsync<List<RecipeSummary>>("/api/recipes"));
        Assert.Equal((1, 4), (listed.AtHome, listed.IngredientCount));
    }

    [Fact]
    public async Task Branded_food_at_home_counts_for_a_plain_ingredient()
    {
        var res = await Client.PostAsJsonAsync("/api/inventory", new { name = "Alpsko mleko 3,5%", quantity = 1000, unit = "Ml", category = "Dairy" });
        res.EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync("/api/inventory", new { name = "Milk chocolate bar", quantity = 100, category = "Snacks" })).EnsureSuccessStatusCode();
        var recipe = await Create(new { title = "Kakav", servings = 1, ingredients = new[] { "2 dl mleka" } });
        Assert.Equal("Alpsko mleko 3,5%", recipe.Ingredients.Single().AtHome);
    }

    [Fact]
    public async Task Can_be_changed_and_deleted()
    {
        var recipe = await Create(Pancakes);
        (await Client.PutAsJsonAsync($"/api/recipes/{recipe.Id}", new { title = "Crêpes", servings = 4, ingredients = new[] { "1 l mleka" } })).EnsureSuccessStatusCode();
        Assert.Equal(("Crêpes", 4), ((await GetAsync<RecipeResponse>($"/api/recipes/{recipe.Id}")) is var r ? (r.Title, r.Servings) : default));
        (await Client.DeleteAsync($"/api/recipes/{recipe.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/recipes/{recipe.Id}")).StatusCode);
    }

    [Theory]
    [InlineData("""{"servings":2,"ingredients":["1 egg"]}""")]
    [InlineData("""{"title":"X","servings":0,"ingredients":["1 egg"]}""")]
    [InlineData("""{"title":"X","servings":2}""")]
    public async Task Title_servings_and_ingredients_are_needed(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsync("/api/recipes",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).StatusCode);

    [Theory]
    [InlineData("https://www.tiktok.com/@a/video/1", "screenshot")]
    [InlineData("file:///etc/passwd", "link")]
    [InlineData("nonsense", "link")]
    public async Task Links_that_cannot_work_are_explained(string url, string hint)
    {
        var res = await Client.PostAsJsonAsync("/api/recipes/read-link", new { url });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains(hint, (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Screenshot_is_read_by_claude()
    {
        Claude.Json = """{"title":"Omelette","servings":1,"minutes":null,"ingredients":["3 eggs"],"steps":["Fry."]}""";
        var file = new ByteArrayContent([1]);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var res = await Client.PostAsync("/api/recipes/read-photo", new MultipartFormDataContent { { file, "file", "r.pdf" } });
        Assert.Equal("Omelette", (await res.Content.ReadFromJsonAsync<RecipeDraft>(Json))!.Title);
    }
}
