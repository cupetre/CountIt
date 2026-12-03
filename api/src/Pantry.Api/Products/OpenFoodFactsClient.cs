using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Pantry.Api.Products;

public interface IOpenFoodFactsClient
{
    Task<OffProduct?> FindByBarcodeAsync(string barcode, CancellationToken ct);
    Task<IReadOnlyList<OffProduct>> SearchAsync(string query, CancellationToken ct);
}

public class OpenFoodFactsOptions
{
    public string? ContactEmail { get; set; }
    public double SearchGapSeconds { get; set; } = 6;
}

/// <summary>Open Food Facts allows about 10 searches a minute, so searches wait their turn app-wide.</summary>
public class OpenFoodFactsThrottle(IOptions<OpenFoodFactsOptions> options)
{
    private readonly SemaphoreSlim _gate = new(1);
    private readonly TimeSpan _gap = TimeSpan.FromSeconds(options.Value.SearchGapSeconds);
    private long? _last;

    public async Task WaitAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_last is { } last && _gap - TimeProvider.System.GetElapsedTime(last) is { Ticks: > 0 } wait)
                await Task.Delay(wait, ct);
            _last = TimeProvider.System.GetTimestamp();
        }
        finally
        {
            _gate.Release();
        }
    }
}

public class OpenFoodFactsClient(
    HttpClient http, IOptions<OpenFoodFactsOptions> options, OpenFoodFactsThrottle throttle,
    ILogger<OpenFoodFactsClient> log) : IOpenFoodFactsClient
{
    private const string Fields = "code,product_name,brands,nutriments,nutriscore_grade,nova_group,categories_tags,quantity,product_quantity";

    public async Task<OffProduct?> FindByBarcodeAsync(string barcode, CancellationToken ct)
    {
        // Single products have their own, much higher limit, so no waiting here.
        var json = await GetAsync($"/api/v2/product/{barcode}?fields={Fields}", barcode, ct);
        return json is { } found && found.TryGetProperty("product", out var product) ? Map(product) : null;
    }

    public async Task<IReadOnlyList<OffProduct>> SearchAsync(string query, CancellationToken ct)
    {
        await throttle.WaitAsync(ct);
        var json = await GetAsync($"/cgi/search.pl?search_terms={Uri.EscapeDataString(query)}&search_simple=1&action=process&json=1" +
                                  $"&page_size=5&fields={Fields}", query, ct);
        return json is { } found && found.TryGetProperty("products", out var products)
            ? products.EnumerateArray().Select(Map).OfType<OffProduct>().Where(p => p.Per100 is not null).ToList()
            : [];
    }

    private async Task<JsonElement?> GetAsync(string url, string what, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var contact = options.Value.ContactEmail is { Length: > 0 } email ? $" ({email})" : "";
            request.Headers.TryAddWithoutValidation("User-Agent", $"Pantry/1.0{contact}");

            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            // Nutrition data is nice to have. A receipt must not fail because this service is down.
            log.LogWarning(e, "Open Food Facts failed for {What}", what);
            return null;
        }
    }

    // Contributors type these in, so numbers sometimes arrive as strings. Nutrients sit in their own object.
    private static OffProduct? Map(JsonElement p) => OffMapping.Map(name =>
        (p.TryGetProperty(name, out var value)
            || (p.TryGetProperty("nutriments", out var n) && n.ValueKind == JsonValueKind.Object && n.TryGetProperty(name, out value)))
            ? value.ValueKind == JsonValueKind.Array ? string.Join(',', value.EnumerateArray()) : value.ToString()
            : null);
}
