using System.Text.Json;

namespace Pantry.Api.Products;

public record UsdaFood(string FdcId, string Name, Nutrition Per100);

public interface IUsdaClient
{
    Task<IReadOnlyList<UsdaFood>> SearchGenericAsync(string query, CancellationToken ct);
}

public class UsdaClient(HttpClient http, IConfiguration config, ILogger<UsdaClient> log) : IUsdaClient
{
    public async Task<IReadOnlyList<UsdaFood>> SearchGenericAsync(string query, CancellationToken ct)
    {
        if (config["Usda:ApiKey"] is not { Length: > 0 } key) return [];
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"/fdc/v1/foods/search?query={Uri.EscapeDataString(query)}&dataType=Foundation,SR%20Legacy&pageSize=3");
            request.Headers.Add("X-Api-Key", key); // not in the URL, so it never reaches a log
            using var response = await http.SendAsync(request, ct);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return json.GetProperty("foods").EnumerateArray().Select(Map).ToList();
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "USDA search failed for {Query}", query);
            return [];
        }
    }

    private static UsdaFood Map(JsonElement food)
    {
        var values = new Dictionary<string, decimal>();
        foreach (var n in food.GetProperty("foodNutrients").EnumerateArray())
            if (n.TryGetProperty("nutrientNumber", out var number) && n.TryGetProperty("value", out var value)
                && value.ValueKind == JsonValueKind.Number)
                values[number.GetString()!] = Math.Max(0, value.GetDecimal());

        decimal? Get(string number) => values.TryGetValue(number, out var v) ? decimal.Round(v, 2) : null;

        var protein = Get("203") ?? 0;
        var carbs = Get("205") ?? 0;
        var fat = Get("204") ?? 0;
        return new UsdaFood(food.GetProperty("fdcId").ToString(), food.GetProperty("description").GetString()!,
            new Nutrition(Get("208") ?? 4 * protein + 4 * carbs + 9 * fat, protein, carbs, fat,
                Get("291"), Get("269"), Get("307") is { } sodiumMg ? decimal.Round(sodiumMg * 2.5m / 1000, 2) : null));
    }
}
