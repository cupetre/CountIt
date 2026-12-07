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

    /// <summary>
    /// Uses the picked product, or one someone already added by this name. Details you give correct it for everyone,
    /// because there is one shared food list.
    /// </summary>
    private async Task<Product> ProductForAsync(Guid userId, AddFoodRequest food, CancellationToken ct)
    {
        var name = food.Name?.Trim() ?? "";
        var lower = name.ToLower();
        // A typed name never picks a stranger from the catalogue: ten brands can sell the same "Ajvar".
        // A plain food like "Banana" has no brand, and a food someone typed in is what people here call it.
        var products = food.ProductId is { } picked
            ? db.Products.Where(p => p.Id == picked)
            : db.Products.Where(p => (p.Name.ToLower() == lower || p.LocalName!.ToLower() == lower)
                                     && (p.UserId != null || p.LocalName != null || db.InventoryItems.Any(i => i.UserId == userId && i.ProductId == p.Id)));
        var known = await products.OrderBy(p => p.UserId != userId).ThenBy(p => p.UserId == null).ThenBy(p => p.Id).FirstOrDefaultAsync(ct);
        if (known is null && name.Length == 0) throw new ItemNotActiveException();

        var barcode = Barcodes.Normalize(food.Barcode);
        var hasDetails = food.Category is not null || food.Per100 is not null || food.GramsPerPiece is not null
                         || (barcode is not null && barcode != known?.Barcode);
        if (known is not null && !hasDetails) return known;

        var product = known ?? db.Products.Add(new Product
        {
            UserId = userId, Name = name, Category = FoodCategory.Other, Source = NutritionSource.Manual,
        }).Entity;
        if (known is not null) product.MarkEdited(userId, clock.UtcNow);
        product.Barcode = barcode ?? product.Barcode;
        product.Category = food.Category ?? product.Category;
        product.GramsPerPiece = food.GramsPerPiece ?? product.GramsPerPiece;
        if (food.Per100 is not null) product.Per100 = food.Per100;
        // An estimate someone filled in is now real. A catalogue product keeps its source, so updates still find it.
        if (food.Per100 is not null && product.Source == NutritionSource.Estimate) product.Source = NutritionSource.Manual;
        return product;
    }
}
