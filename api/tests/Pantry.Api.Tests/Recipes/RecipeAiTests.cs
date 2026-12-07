using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Pantry.Api.Claude;
using Pantry.Api.Recipes;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Recipes;

public class RecipeAiTests : AppTest
{
    private const string Caption =
        "High Protein Tikka Rolls 81g Protein Ingredients 👇 - 600g Chicken Breast - 125g Greek Yoghurt Macros per serving (4 total) #highprotein";

    private const string FromClaude = """
        {"title":"High Protein Tikka Rolls","servings":4,"minutes":null,
         "ingredients":["600 g chicken breast","125 g Greek yoghurt"],"steps":["Marinate the chicken."]}
        """;

    private readonly StubHttpHandler _web = new(r => new HttpResponseMessage
    {
        Content = new StringContent(r.RequestUri!.Host == "blog.test"
            ? "<html><head><script>track()</script><style>p{}</style></head><body><nav>Home</nav><h1>Gran's soup</h1>" +
              "<p>You need 2 carrots and 1 onion.</p><footer>© 2026</footer></body></html>"
            : "<html>nothing</html>"),
    });

    public override Task InitializeAsync()
    {
        Pages = new PageFetcher(new HttpClient(_web));
        return base.InitializeAsync();
    }

    private async Task<HttpResponseMessage> ReadText(string text) =>
        await Client.PostAsJsonAsync("/api/recipes/read-text", new { text });

    [Fact]
    public async Task With_a_key_claude_sorts_a_caption_using_the_cheap_text_model()
    {
        ClaudeSettings.ApiKey = "key";
        Claude.Json = FromClaude;
        var draft = await (await ReadText(Caption)).Content.ReadFromJsonAsync<RecipeDraft>(Json);

        Assert.Equal(("High Protein Tikka Rolls", 4), (draft!.Title, draft.Servings));
        Assert.Equal(["600 g chicken breast", "125 g Greek yoghurt"], draft.Ingredients);
        Assert.Equal("claude-haiku-5-5", Claude.LastModel);
    }

    [Fact]
    public async Task Without_a_key_the_free_reader_still_works()
    {
        Claude.Error = new InvalidOperationException("Claude must not be asked.");
        var draft = await (await ReadText("Pancakes\n2 eggs\n200 ml milk")).Content.ReadFromJsonAsync<RecipeDraft>(Json);
        Assert.Equal(["2 eggs", "200 ml milk"], draft!.Ingredients);
    }

    [Fact]
    public async Task When_claude_is_down_the_free_reader_takes_over()
    {
        ClaudeSettings.ApiKey = "key";
        Claude.Error = new ClaudeUnavailableException("busy");
        var draft = await (await ReadText("Pancakes\n2 eggs\n200 ml milk")).Content.ReadFromJsonAsync<RecipeDraft>(Json);
        Assert.Equal("Pancakes", draft!.Title);
    }

    [Fact]
    public async Task Website_without_recipe_data_is_read_by_claude_from_its_text()
    {
        ClaudeSettings.ApiKey = "key";
        Claude.Json = """{"title":"Gran's soup","servings":1,"minutes":null,"ingredients":["2 carrots","1 onion"],"steps":[]}""";

        var res = await Client.PostAsJsonAsync("/api/recipes/read-link", new { url = "https://blog.test/soup" });
        var draft = await res.Content.ReadFromJsonAsync<RecipeDraft>(Json);

        Assert.Equal(("Gran's soup", "https://blog.test/soup"), (draft!.Title, draft.SourceUrl));
        var sent = Assert.IsType<ClaudeContent.Text>(Claude.LastContent[0]).Value;
        Assert.Contains("You need 2 carrots and 1 onion.", sent);
        Assert.DoesNotContain("track()", sent);
        Assert.DoesNotContain("Home", sent); // menus and footers are left out
    }

    [Fact]
    public async Task Without_a_key_such_a_website_says_what_to_do_instead()
    {
        var res = await Client.PostAsJsonAsync("/api/recipes/read-link", new { url = "https://blog.test/soup" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("Copy the text", (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Page_without_any_recipe_is_explained()
    {
        ClaudeSettings.ApiKey = "key";
        Claude.Json = """{"title":"","servings":1,"minutes":null,"ingredients":[],"steps":[]}""";
        var res = await Client.PostAsJsonAsync("/api/recipes/read-link", new { url = "https://empty.test/" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
    }
}
