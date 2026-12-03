using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Tracking;

namespace Pantry.Api.Recipes;

public record IngredientResponse(string Text, string? AtHome);

/// <summary>Finds out which ingredients you have and what a serving contains.</summary>
public class RecipeMatcher(PantryDbContext db)
{
    private List<Product>? _plainFoods;
    private List<Product>? _atHome;

    public async Task<(List<IngredientResponse> Ingredients, MacroTotals PerServing)> MatchAsync(Recipe recipe, CancellationToken ct)
    {
        _plainFoods ??= await db.Products.AsNoTracking().Where(p => p.UserId == null && p.LocalName != null).ToListAsync(ct);
        _atHome ??= await db.InventoryItems.AsNoTracking()
            .Where(i => i.UserId == recipe.UserId && i.Status == InventoryStatus.Active)
            .OrderBy(i => i.ExpiresOn).Select(i => i.Product).ToListAsync(ct);

        var total = MacroTotals.Zero;
        var ingredients = new List<IngredientResponse>();
        foreach (var line in recipe.Ingredients)
        {
            var ingredient = Ingredient.Parse(line);
            var food = _plainFoods.FirstOrDefault(p => ingredient.Is(p.Name) || ingredient.Is(p.LocalName!));
            var home = food is null
                ? _atHome.FirstOrDefault(p => Ingredient.Mentions(p.Name, Ingredient.Words(ingredient.Name)))
                : _atHome.FirstOrDefault(p => p.Id == food.Id || IsKindOf(p, food));
            ingredients.Add(new(line, home?.Name));
            total += MacrosOf(ingredient, food ?? home);
        }
        return (ingredients, new(PerServing(total.Kcal), PerServing(total.ProteinG), PerServing(total.CarbsG),
            PerServing(total.FatG), total.Incomplete));

        decimal PerServing(decimal value) => decimal.Round(value / recipe.Servings, 1);
    }

    /// <summary>"Alpsko mleko 3,5%" is milk. "Milk chocolate" isn't, because it is another kind of food.</summary>
    private static bool IsKindOf(Product product, Product food) =>
        (product.Category == food.Category || product.Category == FoodCategory.Other)
        && (Ingredient.Mentions(product.Name, Ingredient.Words(food.Name))
            || Ingredient.Mentions(product.Name, Ingredient.Words(food.LocalName!)));

    private static MacroTotals MacrosOf(Ingredient ingredient, Product? food)
    {
        if (ingredient.Quantity is not { } quantity) return MacroTotals.Zero; // salt to taste
        // A teaspoon of a spice we don't know adds next to nothing.
        if (food is null) return ingredient.Unit == Unit.Ml && quantity <= 5 ? MacroTotals.Zero : MacroTotals.Unknown;

        // A cup of flour weighs about half as much as a cup of milk.
        var isLiquid = food.Category is FoodCategory.Drinks or FoodCategory.Dairy or FoodCategory.Condiments;
        if (ingredient.Unit == Unit.Ml && !isLiquid) quantity *= 0.6m;
        return MacroMath.For(food.Per100, quantity, ingredient.Unit!.Value, food.GramsPerPiece);
    }
}
