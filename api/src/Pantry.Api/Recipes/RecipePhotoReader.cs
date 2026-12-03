using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Receipts;

namespace Pantry.Api.Recipes;

/// <summary>Reads a screenshot or photo of a recipe with Claude.</summary>
public class RecipePhotoReader(IClaudeClient claude, IOptions<ClaudeOptions> options)
{
    private const string Prompt = """
        You copy recipes out of pictures: screenshots of videos, posts and websites, or photos of cookbooks. Keep the
        language of the picture. Put each ingredient with its amount in its own entry, such as "200 g flour". Write each
        step as its own entry. Only use what the picture shows. If it has no recipe, return empty lists.
        servings is 1 and minutes is null when the picture doesn't say.
        """;

    private static readonly JsonObject Schema = JsonSchema.Object(new()
    {
        ["title"] = JsonSchema.Type("string"),
        ["servings"] = JsonSchema.Type("integer"),
        ["minutes"] = JsonSchema.Nullable(JsonSchema.Type("integer")),
        ["ingredients"] = JsonSchema.List(JsonSchema.Type("string")),
        ["steps"] = JsonSchema.List(JsonSchema.Type("string")),
    });

    public async Task<RecipeDraft?> ReadAsync(byte[] data, string mediaType, CancellationToken ct)
    {
        var json = await claude.ExtractAsync(options.Value.ReceiptModel, Prompt,
            [.. ReceiptImagePreparer.Prepare(data, mediaType), new ClaudeContent.Text("Copy this recipe.")], Schema, ct);
        var draft = json.Deserialize<RecipeDraft>(JsonSerializerOptions.Web);
        return draft?.Ingredients.Count > 0 ? draft with { Servings = Math.Clamp(draft.Servings, 1, 100) } : null;
    }
}
