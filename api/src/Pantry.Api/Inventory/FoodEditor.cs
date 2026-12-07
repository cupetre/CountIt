using Pantry.Api.Common;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Data;
using Pantry.Api.Products;

namespace Pantry.Api.Inventory;

public record EditFoodRequest(string? Name, FoodCategory? Category, Products.Nutrition? Per100, decimal? GramsPerPiece)
{
    public Dictionary<string, string[]> Errors()
    {
        var errors = new Dictionary<string, string[]>();
        if (Name is not null && Name.Trim().Length is not (> 0 and <= 200)) errors["name"] = ["Enter a name."];
        if (GramsPerPiece is not null and not (> 0 and <= 100_000)) errors["gramsPerPiece"] = ["The weight of one piece must be more than zero."];
        if (Per100 is not null && !(Per100.Kcal is >= 0 and <= 950 && Per100.ProteinG is >= 0 and <= 100
                                    && Per100.CarbsG is >= 0 and <= 100 && Per100.FatG is >= 0 and <= 100))
            errors["per100"] = ["Nutrition is per 100 g, so check the numbers."];
        return errors;
    }
}

/// <summary>Corrects what a food is called or contains, for everyone: there is one shared food list.</summary>
public class FoodEditor(PantryDbContext db, IClock clock)
{
    public async Task<bool> EditAsync(Guid userId, Guid itemId, EditFoodRequest change, CancellationToken ct)
    {
        var item = await db.InventoryItems.Include(i => i.Product).SingleOrDefaultAsync(i => i.Id == itemId && i.UserId == userId, ct);
        if (item is null) return false;

        var food = item.Product;
        food.Name = change.Name?.Trim() ?? food.Name;
        food.Category = change.Category ?? food.Category;
        food.GramsPerPiece = change.GramsPerPiece ?? food.GramsPerPiece;
        if (change.Per100 is not null) food.Per100 = change.Per100;
        // An estimate someone filled in is now real. A catalogue product keeps its source, so updates still find it.
        if (change.Per100 is not null && food.Source == NutritionSource.Estimate) food.Source = NutritionSource.Manual;
        food.MarkEdited(userId, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
