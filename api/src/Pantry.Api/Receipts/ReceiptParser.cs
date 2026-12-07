using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public interface IReceiptParser
{
    Task<ParsedReceipt> ParseAsync(IReadOnlyList<ClaudeContent> parts, CancellationToken ct);
}

public class ReceiptParser(IClaudeClient claude, IOptions<ClaudeOptions> options) : IReceiptParser
{
    private const string Prompt = """
        You read grocery receipts from Slovenia, Croatia and North Macedonia. Product names are abbreviated and may be
        in Slovenian, Croatian or Macedonian. Return every printed product line, in order.

        If there are several images, they are one receipt cut from top to bottom. Neighbouring images overlap, so the
        last lines of one can repeat at the start of the next. Return repeated lines once.

        - store: the short brand name, such as "Lidl", "Spar" or "Mercator", not the legal company name.
        - purchased_at: the printed local date and time with its offset, +01:00 in winter or +02:00 in summer.
        - Discounts ("POPUST", "AKCIJA") are separate lines with a negative line_total, right below the product.
        - count: how many were bought. weight_kg: only for goods weighed at the till. pack_amount and pack_unit: the
          size of one package. Use the size printed on the line. If none is printed, give the usual size of that product
          in Slovenian shops when you know it (a skyr cup is 150 g, grated cheese 200 g, a pack of chicken about 500 g,
          10 eggs, 1 l milk). Null only when you can't tell. The user checks these.
        - is_food is false for deposits ("povratna embalaža"), bags ("vrečka"), discounts and everything not eaten or drunk.
        - guess_name_local: the name as it would appear on the package. guess_name_en: a generic English name
          that starts with the food itself, such as "chicken breast raw" or "yogurt plain".
        - grams_per_piece: typical weight of one piece when the product is counted, else null.
        - est_per100: your estimate per 100 g or 100 ml. Zeros for things that are not food.
        - confidence: from 0 to 1, how sure you are about what the product is.
        """;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonObject Schema = JsonSchema.Object(new()
    {
        ["store"] = JsonSchema.Type("string"),
        ["purchased_at"] = new JsonObject { ["type"] = "string", ["format"] = "date-time" },
        ["total"] = JsonSchema.Type("number"),
        ["lines"] = new JsonObject
        {
            ["type"] = "array",
            ["items"] = JsonSchema.Object(new()
            {
                ["raw_text"] = JsonSchema.Type("string"),
                ["count"] = JsonSchema.Type("number"),
                ["pack_amount"] = JsonSchema.Nullable(JsonSchema.Type("number")),
                ["pack_unit"] = JsonSchema.Nullable(JsonSchema.Enum("g", "kg", "ml", "l", "pcs")),
                ["weight_kg"] = JsonSchema.Nullable(JsonSchema.Type("number")),
                ["unit_price"] = JsonSchema.Nullable(JsonSchema.Type("number")),
                ["line_total"] = JsonSchema.Type("number"),
                ["is_food"] = JsonSchema.Type("boolean"),
                ["guess_name_local"] = JsonSchema.Type("string"),
                ["guess_name_en"] = JsonSchema.Type("string"),
                ["category"] = JsonSchema.Enum(System.Enum.GetNames<FoodCategory>()),
                ["grams_per_piece"] = JsonSchema.Nullable(JsonSchema.Type("number")),
                ["est_per100"] = JsonSchema.Object(new()
                {
                    ["kcal"] = JsonSchema.Type("number"),
                    ["protein_g"] = JsonSchema.Type("number"),
                    ["carbs_g"] = JsonSchema.Type("number"),
                    ["fat_g"] = JsonSchema.Type("number"),
                    ["fiber_g"] = JsonSchema.Type("number"),
                    ["sugar_g"] = JsonSchema.Type("number"),
                    ["salt_g"] = JsonSchema.Type("number"),
                }),
                ["confidence"] = JsonSchema.Type("number"),
            }),
        },
    });

    public async Task<ParsedReceipt> ParseAsync(IReadOnlyList<ClaudeContent> parts, CancellationToken ct)
    {
        var json = await claude.ExtractAsync(options.Value.ReceiptModel, Prompt,
            [.. parts, new ClaudeContent.Text("Read this receipt.")], Schema, ct);
        return ReceiptNormalizer.Normalize(json.Deserialize<RawReceipt>(Json)
                                           ?? throw new JsonException("Claude returned an empty receipt"));
    }
}
