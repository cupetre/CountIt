using Pantry.Api.Common;

namespace Pantry.Api.Tracking;

/// <summary>One part of a meal. Its nutrition is worked out when the meal is saved.</summary>
public record MealIngredient(Guid? ProductId, string Name, decimal Quantity, Unit Unit, MacroTotals Macros);

/// <summary>
/// A meal anyone can add and everyone can use, such as chicken curry with rice: its main ingredients and what they add
/// up to for one portion. Logging it adds one entry with that nutrition.
/// </summary>
public class Meal
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public required List<MealIngredient> Ingredients { get; set; }
    public required MacroTotals Macros { get; set; }

    /// <summary>The name and ingredient names, folded to lower case without accents, for searching.</summary>
    public string SearchText { get; set; } = "";

    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? EditedBy { get; set; }
    public DateTimeOffset? EditedAt { get; set; }

    public void Fill(string name, List<MealIngredient> ingredients)
    {
        (Name, Ingredients) = (name, ingredients);
        Macros = ingredients.Aggregate(MacroTotals.Zero, (sum, i) => sum + i.Macros);
        SearchText = " " + TextNormalizer.Fold(string.Join(' ', [name, .. ingredients.Select(i => i.Name)])).ToLowerInvariant();
    }
}
