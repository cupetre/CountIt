using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pantry.Api.Claude;

/// <summary>
/// Development only, when no API key is set: every upload reads as the same sample receipt,
/// so the app can be tried without an Anthropic account.
/// </summary>
public class SampleReceiptClient : IClaudeClient
{
    public Task<JsonElement> ExtractAsync(
        string model, string system, IReadOnlyList<ClaudeContent> content, JsonObject schema, CancellationToken ct)
    {
        if (schema["properties"]?["lines"] is null)
            throw new ClaudeRequestException("Reading pictures needs an Anthropic API key. The README shows how to add it.");

        object[] lines =
        [
            Line("PIŠČ. FILE", 5.33, "Piščančji file", "chicken breast raw", "Poultry", 0.95, weightKg: 0.534),
            Line("SKYR NAT 400G", 3.98, "Skyr naravni", "skyr plain", "Dairy", 0.92, count: 2, pack: 400, packUnit: "g"),
            Line("POPUST", -0.40, "Popust", "discount", "Other", 1, isFood: false),
            Line("JAJCA M10", 2.69, "Jajca", "egg whole raw", "Eggs", 0.97, pack: 10, packUnit: "pcs", gramsPerPiece: 55),
            Line("ŠPINAČA BABY", 1.79, "Baby špinača", "spinach raw", "LeafyVeg", 0.93, pack: 125, packUnit: "g"),
            Line("BAR. RIŽ 1KG", 2.49, "Riž parboiled", "rice white dry", "DryGoods", 0.6, pack: 1, packUnit: "kg"),
            Line("ML.PINJ. 3,5", 2.58, "Alpsko mleko 3,5%", "milk whole", "Dairy", 0.55, count: 2, pack: 1, packUnit: "l"),
            Line("VREČKA", 0.25, "Nakupovalna vrečka", "shopping bag", "Other", 0.99, isFood: false),
        ];
        return Task.FromResult(JsonSerializer.SerializeToElement(new
        {
            store = "Sample Store",
            purchased_at = DateTimeOffset.UtcNow,
            total = 18.71,
            lines,
        }));
    }

    private static object Line(string raw, double total, string local, string en, string category, double confidence,
        double count = 1, double? pack = null, string? packUnit = null, double? weightKg = null, bool isFood = true,
        double? gramsPerPiece = null) => new
    {
        raw_text = raw, count, pack_amount = pack, pack_unit = packUnit, weight_kg = weightKg, unit_price = (double?)null,
        line_total = total, is_food = isFood, guess_name_local = local, guess_name_en = en, category,
        grams_per_piece = gramsPerPiece,
        est_per100 = new { kcal = 100, protein_g = 5, carbs_g = 10, fat_g = 4, fiber_g = 0, sugar_g = 0, salt_g = 0 },
        confidence,
    };
}
