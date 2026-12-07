using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Claude;

/// <summary>The owner pays for Claude, so each person gets a few AI readings a day.</summary>
public class ClaudeAllowanceTests : AppTest
{
    private const string Recipe = """{"title":"Pancakes","servings":2,"minutes":null,"ingredients":["2 eggs"],"steps":[]}""";

    public override Task InitializeAsync()
    {
        ClaudeSettings.ApiKey = "key";
        ClaudeSettings.DailyLimitPerPerson = 2;
        return base.InitializeAsync();
    }

    private Task<HttpResponseMessage> ReadText(HttpClient client) =>
        client.PostAsJsonAsync("/api/recipes/read-text", new { text = "Pancakes\n2 eggs\n200 ml milk" });

    private static Task<HttpResponseMessage> ReadPhoto(HttpClient client)
    {
        var file = new ByteArrayContent([1, 2, 3]);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return client.PostAsync("/api/recipes/read-photo", new MultipartFormDataContent { { file, "file", "recipe.png" } });
    }

    [Fact]
    public async Task After_todays_readings_pasted_text_goes_to_the_free_reader()
    {
        Claude.Json = Recipe;
        await ReadText(Client);
        await ReadText(Client);
        var third = await (await ReadText(Client)).Content.ReadFromJsonAsync<RecipeDraft>(Json);

        Assert.Equal(2, Claude.Calls);
        Assert.Equal(["2 eggs", "200 ml milk"], third!.Ingredients); // the free reader keeps every line
    }

    [Fact]
    public async Task A_photo_after_todays_readings_says_why_and_what_to_do()
    {
        Claude.Json = Recipe;
        await ReadText(Client);
        await ReadText(Client);
        var res = await ReadPhoto(Client);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("used today's 2 AI readings", await res.Content.ReadAsStringAsync());
        Assert.Equal(2, Claude.Calls);
    }

    [Fact]
    public async Task A_receipt_without_phone_text_fails_clearly_once_readings_are_used_up()
    {
        await ScanAsync();
        await ScanAsync();
        var third = await ScanAsync();

        Assert.Equal(ReceiptStatus.ParseFailed, third.Status);
        Assert.Contains("used today's 2 AI readings", third.Error);
        Assert.Equal(2, Claude.Calls);
    }

    [Fact]
    public async Task Each_person_has_their_own_readings_and_they_come_back_the_next_day()
    {
        Claude.Json = Recipe;
        await ReadText(Client);
        await ReadText(Client);

        var ana = await InviteAsync("ana@example.com");
        await ReadText(ana);
        Assert.Equal(3, Claude.Calls);

        Clock.UtcNow = Clock.UtcNow.AddDays(1);
        await ReadText(Client);
        Assert.Equal(4, Claude.Calls);
    }
}
