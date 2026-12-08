using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;

namespace Pantry.Api.Tests.Infrastructure;

/// <summary>A signed-in client on a fresh database, with Claude and the nutrition sources faked.</summary>
public abstract class AppTest : IAsyncLifetime
{
    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly ApiFactory _factory = new();
    private static int _fileNumber;

    protected FakeClaudeClient Claude { get; } = new();
    protected ClaudeOptions ClaudeSettings { get; } = new();
    protected FakeOpenFoodFacts Off { get; } = new()
    {
        ByQuery = q => new(q, q, "Milbona", new(63, 11, 4, 0.2m, null, 4, 0.1m), 'A', 1),
    };
    protected FakeUsda Usda { get; } = new() { Result = new("2", "Chicken breast", new(110, 23, 0, 2, 0, 0, 0.15m)) };
    protected FixedClock Clock { get; } = new(new(2026, 12, 2, 18, 0, 0, TimeSpan.Zero));
    protected HttpClient Client { get; private set; } = null!;

    /// <summary>Set before InitializeAsync to answer web pages from memory.</summary>
    protected PageFetcher? Pages { get; set; }

    public virtual async Task InitializeAsync()
    {
        _factory.Replace<IClaudeClient>(Claude);
        _factory.Replace(Options.Create(ClaudeSettings));
        _factory.Replace<IOpenFoodFactsClient>(Off);
        _factory.Replace<IUsdaClient>(Usda);
        _factory.Replace<IClock>(Clock);
        if (Pages is not null) _factory.Replace(Pages);
        await _factory.InitializeAsync();
        Client = await _factory.CreateAuthedClientAsync();
    }

    public Task DisposeAsync() => ((IAsyncLifetime)_factory).DisposeAsync();

    /// <summary>The owner invites someone else, who signs up. Returns their signed-in client.</summary>
    protected async Task<HttpClient> InviteAsync(string email)
    {
        (await Client.PostAsJsonAsync("/api/invites", new { email })).EnsureSuccessStatusCode();
        var client = _factory.CreateClient();
        var credentials = new { email, password = ApiFactory.Password };
        (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/login?useCookies=true", credentials)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>A client that isn't signed in.</summary>
    protected HttpClient CreateClient() => _factory.CreateClient();

    /// <summary>From here on, the helpers act as this person.</summary>
    protected void ActAs(HttpClient client) => Client = client;

    protected IImageStore Images => _factory.Services.GetRequiredService<IImageStore>();

    protected async Task<T> InDb<T>(Func<PantryDbContext, Task<T>> query)
    {
        using var scope = _factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<PantryDbContext>());
    }

    /// <summary>Uploads a PDF. Without content, every call sends a different file.</summary>
    protected Task<HttpResponseMessage> UploadAsync(byte[]? content = null, string? text = null)
    {
        var file = new ByteArrayContent(content ?? BitConverter.GetBytes(Interlocked.Increment(ref _fileNumber)));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        var form = new MultipartFormDataContent { { file, "file", "receipt.pdf" } };
        if (text is not null) form.Add(new StringContent(text), "text");
        return Client.PostAsync("/api/receipts", form);
    }

    /// <summary>Uploads a receipt and waits until it has been read.</summary>
    protected async Task<ReceiptResponse> ScanAsync(string? text = null)
    {
        var res = await UploadAsync(text: text);
        res.EnsureSuccessStatusCode();
        return await WaitUntilReadAsync((await res.Content.ReadFromJsonAsync<UploadResponse>(Json))!.Id);
    }

    /// <summary>Scans the fixture receipt and adds it to the inventory: chicken, skyr and eggs.</summary>
    protected async Task<List<InventoryItemResponse>> StockUpAsync()
    {
        var receipt = await ScanAsync();
        (await Client.PostAsync($"/api/receipts/{receipt.Id}/commit", null)).EnsureSuccessStatusCode();
        return await GetAsync<List<InventoryItemResponse>>("/api/inventory");
    }

    protected async Task<ReceiptResponse> WaitUntilReadAsync(Guid id)
    {
        for (var i = 0; i < 200; i++)
        {
            var receipt = await GetAsync<ReceiptResponse>($"/api/receipts/{id}");
            if (receipt.Status is not (ReceiptStatus.Uploaded or ReceiptStatus.Parsing)) return receipt;
            await Task.Delay(50);
        }
        throw new TimeoutException($"Receipt {id} was never read.");
    }

    protected async Task<T> GetAsync<T>(string url) => (await Client.GetFromJsonAsync<T>(url, Json))!;

    /// <summary>Makes Claude unsure about the chicken on the fixture receipt.</summary>
    protected void MakeChickenUncertain() => Claude.Json = Claude.Json.Replace("\"confidence\": 0.95", "\"confidence\": 0.5");
}
