using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Products;

namespace Pantry.Api.Inventory;

/// <summary>Food added by hand. Only the quantity and a name are required, or a product picked from a list or barcode.</summary>
public record AddFoodRequest(
    string? Name, Guid? ProductId, string? Barcode, decimal? Quantity, Unit? Unit, StorageLocation? Location, FoodCategory? Category, DateOnly? LabelExpiry,
    decimal? Price, decimal? GramsPerPiece, Products.Nutrition? Per100)
{
    public Dictionary<string, string[]> Errors()
    {
        var errors = new Dictionary<string, string[]>();
        void Check(bool ok, string field, string message)
        {
            if (!ok) errors[field] = [message];
        }

        Check(ProductId is not null || Name?.Trim().Length is > 0 and <= 200, "name", "Enter a name.");
        Check(Quantity is > 0 and <= 100_000, "quantity", "Enter how much you have.");
        Check(Barcode is null || Barcodes.Normalize(Barcode) is not null, "barcode", "That isn't a product barcode.");
        Check(Price is null or (>= 0 and <= 10_000), "price", "That price can't be right.");
        Check(GramsPerPiece is null or (> 0 and <= 100_000), "gramsPerPiece", "The weight of one piece must be more than zero.");
        Check(Per100 is null || (Per100.Kcal is >= 0 and <= 900 && Per100.ProteinG is >= 0 and <= 100
                                 && Per100.CarbsG is >= 0 and <= 100 && Per100.FatG is >= 0 and <= 100),
            "per100", "Nutrition is per 100 g, so check the numbers.");
        return errors;
    }
}

public class FoodAdder(PantryDbContext db, IClock clock)
{
    public async Task<Guid> AddAsync(Guid userId, AddFoodRequest food, CancellationToken ct)
    {
        var product = await ProductForAsync(userId, food, ct);
        var location = food.Location
                       // Unknown food goes in the fridge, where the estimate is short.
                       ?? (product.Category == FoodCategory.Other ? StorageLocation.Fridge : ShelfLife.DefaultLocation(product.Category));
        var quantity = food.Quantity!.Value;

        var item = new InventoryItem
        {
            UserId = userId, ProductId = product.Id, QuantityInitial = quantity, QuantityLeft = quantity,
            Unit = food.Unit ?? Unit.G, Location = location, PurchasedOn = clock.Today, Price = food.Price,
            ExpiresOn = food.LabelExpiry ?? ShelfLife.ExpiresOn(clock.Today, product.Category, location, opened: false),
            ExpirySource = food.LabelExpiry is null ? ExpirySource.Estimate : ExpirySource.Label,
        };
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync(ct);
        return item.Id;
    }

    /// <summary>Uses the picked product, or one you already know by this name. Your own details go on your own copy.</summary>
    private async Task<Product> ProductForAsync(Guid userId, AddFoodRequest food, CancellationToken ct)
    {
        var name = food.Name?.Trim() ?? "";
        var lower = name.ToLower();
        var products = db.Products.VisibleTo(userId);
        // A typed name never picks a stranger from the catalogue: ten brands can sell the same "Ajvar".
        // A plain food like "Banana" has no brand, so it is safe to use.
        products = food.ProductId is { } picked
            ? products.Where(p => p.Id == picked)
            : products.Where(p => (p.Name.ToLower() == lower || p.LocalName!.ToLower() == lower)
                                  && (p.UserId == userId || p.LocalName != null || db.InventoryItems.Any(i => i.UserId == userId && i.ProductId == p.Id)));
        var known = await products.OrderBy(p => p.UserId == null).ThenBy(p => p.Id).FirstOrDefaultAsync(ct);
        if (known is null && name.Length == 0) throw new ItemNotActiveException();

        var barcode = Barcodes.Normalize(food.Barcode);
        var hasDetails = food.Category is not null || food.Per100 is not null || food.GramsPerPiece is not null
                         || (barcode is not null && barcode != known?.Barcode);
        if (known is not null && !hasDetails) return known;

        var own = known?.UserId is not null
            ? known
            : db.Products.Add(new Product
            {
                UserId = userId, Name = known?.Name ?? name, LocalName = known?.LocalName, Brand = known?.Brand, Category = known?.Category ?? FoodCategory.Other,
                Per100 = known?.Per100, NutriScore = known?.NutriScore, Nova = known?.Nova,
                GramsPerPiece = known?.GramsPerPiece, Source = NutritionSource.Manual,
                Barcode = known?.Barcode, PackAmount = known?.PackAmount, PackUnit = known?.PackUnit,
            }).Entity;
        own.Barcode = barcode ?? own.Barcode;
        own.Category = food.Category ?? own.Category;
        own.GramsPerPiece = food.GramsPerPiece ?? own.GramsPerPiece;
        if (food.Per100 is not null) (own.Per100, own.Source) = (food.Per100, NutritionSource.Manual);
        return own;
    }
}
