using System.Net;
using Pantry.Api.Recipes;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Recipes;

public class RecipeReaderTests
{
    // The shape okusno.je uses: steps with HTML inside, amounts of 0 for "as needed".
    private const string Page = """
        <html><script type="application/ld+json">{"@type":"BreadcrumbList"}</script>
        <script type="application/ld+json">{"@context":"https://schema.org","@graph":[{"@type":["Recipe"],"name":"Klasične palačinke",
        "recipeYield":"8 oseb","totalTime":"PT1H10M","recipeIngredient":["500 g moke","4 jajca &amp; sol"],
        "recipeInstructions":[{"@type":"HowToSection","itemListElement":[{"@type":"HowToStep","text":"<p>Zmešamo moko.</p>"}]},{"@type":"HowToStep","text":"Spečemo."}]}]}</script></html>
        """;

    [Fact]
    public void Reads_the_recipe_a_website_publishes()
    {
        var recipe = RecipeReader.FromHtml(Page)!;
        Assert.Equal(("Klasične palačinke", 8, 70), (recipe.Title, recipe.Servings, recipe.Minutes));
        Assert.Equal(["500 g moke", "4 jajca & sol"], recipe.Ingredients);
        Assert.Equal(["Zmešamo moko.", "Spečemo."], recipe.Steps);
    }

    [Theory]
    [InlineData("<html>No recipe here</html>")]
    [InlineData("""<script type="application/ld+json">{broken</script>""")]
    public void Page_without_a_recipe_gives_nothing(string html) => Assert.Null(RecipeReader.FromHtml(html));

    [Fact]
    public void Instructions_can_be_one_text()
    {
        var recipe = RecipeReader.FromHtml("""
            <script type="application/ld+json">[{"@type":"Recipe","name":"Soup","recipeYield":["4"],"recipeIngredient":["1 onion"],"recipeInstructions":"Chop.\nCook."}]</script>
            """)!;
        Assert.Equal((4, (int?)null), (recipe.Servings, recipe.Minutes));
        Assert.Equal(["Chop.", "Cook."], recipe.Steps);
    }

    [Fact]
    public void Reads_a_copied_tiktok_caption()
    {
        var recipe = RecipeReader.FromText("""
            High Protein Chicken Noodles! 🍜
            Ingredients 👇🏼
            - 600g Chicken Breast
            - 20ml Soy Sauce
            Salt to taste
            Method
            1. Fry the chicken.
            2. Add the sauce.
            #noodles #highprotein
            """);
        Assert.Equal("High Protein Chicken Noodles!", recipe.Title);
        Assert.Equal(["600g Chicken Breast", "20ml Soy Sauce", "Salt to taste"], recipe.Ingredients);
        Assert.Equal(["Fry the chicken.", "Add the sauce."], recipe.Steps);
    }

    [Fact]
    public void Caption_without_headings_is_sorted_by_amounts()
    {
        var recipe = RecipeReader.FromText("Palačinke\n2 jajci\n200 ml mleka\nVse skupaj dobro zmešamo in spečemo.");
        Assert.Equal(["2 jajci", "200 ml mleka"], recipe.Ingredients);
        Assert.Equal(["Vse skupaj dobro zmešamo in spečemo."], recipe.Steps);
    }

    [Fact]
    public async Task Follows_a_redirect_from_https_to_http_and_back()
    {
        // kulinarika.net really does this, and .NET refuses to follow it by itself.
        var stub = new StubHttpHandler(r => r.RequestUri!.ToString() switch
        {
            "https://site.test/a" => Moved("http://www.site.test/a"),
            "http://www.site.test/a" => Moved("/b"),
            _ => new HttpResponseMessage { Content = new StringContent(r.RequestUri.ToString()) },
        });
        Assert.Equal("http://www.site.test/b", await new PageFetcher(new HttpClient(stub)).GetAsync(new("https://site.test/a"), default));

        static HttpResponseMessage Moved(string to) =>
            new(HttpStatusCode.MovedPermanently) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("2a00:1450:4014:80e::200e", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.18.0.2", false)]
    [InlineData("192.168.178.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:192.168.1.1", false)]
    public void Only_public_addresses_are_opened(string ip, bool allowed) =>
        Assert.Equal(allowed, PageFetcher.IsPublic(IPAddress.Parse(ip)));
}
