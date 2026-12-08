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

    /// <summary>The name in English, for anyone who doesn't read Slovenian. Empty when it would say the same.</summary>
    public string? EnglishName { get; set; }
    public required List<MealIngredient> Ingredients { get; set; }
    public required MacroTotals Macros { get; set; }

    /// <summary>Where the dish is served, such as "Pizzeria Atrij, Koper". Its amounts are guessed from the menu.</summary>
    public string? Place { get; set; }

    /// <summary>Added from the dish list that comes with the app, so a newer list may update it.</summary>
    public bool Listed { get; set; }

    /// <summary>Both names, the place and ingredient names, folded to lower case without accents, for searching.</summary>
    public string SearchText { get; set; } = "";

    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? EditedBy { get; set; }
    public DateTimeOffset? EditedAt { get; set; }

    public void Fill(string name, string? englishName, string? place, List<MealIngredient> ingredients)
    {
        (Name, EnglishName, Place, Ingredients) = (name, englishName, place, ingredients);
        Macros = ingredients.Aggregate(MacroTotals.Zero, (sum, i) => sum + i.Macros);
        SearchText = " " + TextNormalizer.Fold(string.Join(' ', [name, englishName ?? "", place ?? "", .. ingredients.Select(i => i.Name)]))
            .ToLowerInvariant();
    }
}
