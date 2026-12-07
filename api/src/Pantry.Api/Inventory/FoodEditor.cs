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

/// <summary>Corrects what a food is called or contains. Shared products are never changed: you get your own copy.</summary>
public class FoodEditor(PantryDbContext db)
{
    public async Task<bool> EditAsync(Guid userId, Guid itemId, EditFoodRequest change, CancellationToken ct)
    {
        var item = await db.InventoryItems.Include(i => i.Product).SingleOrDefaultAsync(i => i.Id == itemId && i.UserId == userId, ct);
        if (item is null) return false;

        var food = item.Product;
        if (food.UserId != userId)
        {
            var shared = food;
            food = db.Products.Add(new Product
            {
                UserId = userId, Name = shared.Name, LocalName = shared.LocalName, Brand = shared.Brand, Barcode = shared.Barcode,
                Category = shared.Category, Per100 = shared.Per100, NutriScore = shared.NutriScore, Nova = shared.Nova,
                GramsPerPiece = shared.GramsPerPiece, PackAmount = shared.PackAmount, PackUnit = shared.PackUnit,
                Source = NutritionSource.Manual,
            }).Entity;
            await db.SaveChangesAsync(ct);
            // Everything of yours that pointed at the shared product now points at your copy, receipts included.
            await db.InventoryItems.Where(i => i.UserId == userId && i.ProductId == shared.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ProductId, food.Id), ct);
            await db.ProductAliases.Where(a => a.UserId == userId && a.ProductId == shared.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.ProductId, food.Id), ct);
        }

        food.Name = change.Name?.Trim() ?? food.Name;
        food.Category = change.Category ?? food.Category;
        food.GramsPerPiece = change.GramsPerPiece ?? food.GramsPerPiece;
        if (change.Per100 is not null) (food.Per100, food.Source) = (change.Per100, NutritionSource.Manual);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
