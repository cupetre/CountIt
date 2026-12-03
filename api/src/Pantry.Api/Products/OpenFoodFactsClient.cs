using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Pantry.Api.Products;

public record OffProduct(string Code, string Name, string? Brand, Nutrition Per100, char? NutriScore, int? Nova);

public interface IOpenFoodFactsClient
{
    Task<OffProduct?> SearchBestAsync(string query, CancellationToken ct);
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
    public async Task<OffProduct?> SearchBestAsync(string query, CancellationToken ct) =>
        (await SearchAsync(query, ct)).FirstOrDefault();

    public async Task<IReadOnlyList<OffProduct>> SearchAsync(string query, CancellationToken ct)
    {
        await throttle.WaitAsync(ct);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"/cgi/search.pl?search_terms={Uri.EscapeDataString(query)}&search_simple=1&action=process&json=1" +
                "&page_size=5&fields=code,product_name,brands,nutriments,nutriscore_grade,nova_group");
            var contact = options.Value.ContactEmail is { Length: > 0 } email ? $" ({email})" : "";
            request.Headers.TryAddWithoutValidation("User-Agent", $"Pantry/1.0{contact}");

            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return json.GetProperty("products").EnumerateArray().Select(Map).OfType<OffProduct>().ToList();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            // Nutrition data is nice to have. A receipt must not fail because this service is down.
            log.LogWarning(e, "Open Food Facts search failed for {Query}", query);
            return [];
        }
    }

    private static OffProduct? Map(JsonElement p)
    {
        var name = Text(p, "product_name");
        if (name is null || Text(p, "code") is not { } code) return null;
        if (!p.TryGetProperty("nutriments", out var n) || Number(n, "energy-kcal_100g") is not { } kcal) return null;

        var grade = Text(p, "nutriscore_grade");
        return new OffProduct(code, name, Text(p, "brands"),
            new Nutrition(kcal, Number(n, "proteins_100g") ?? 0, Number(n, "carbohydrates_100g") ?? 0,
                Number(n, "fat_100g") ?? 0, Number(n, "fiber_100g"), Number(n, "sugars_100g"), Number(n, "salt_100g")),
            grade is { Length: 1 } && "abcde".Contains(grade)
                ? char.ToUpperInvariant(grade[0])
                : null,
            (int?)Number(p, "nova_group"));
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    // Contributors type these in, so numbers sometimes arrive as strings.
    private static decimal? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.Number or JsonValueKind.String
        && decimal.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d is >= 0 and < 10_000
            ? decimal.Round(d, 2)
            : null;
}
