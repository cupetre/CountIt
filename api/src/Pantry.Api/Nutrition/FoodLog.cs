using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Recipes;

namespace Pantry.Api.Tracking;

public record LogItem(Guid? InventoryItemId, Guid? ProductId, string? Name, decimal Quantity, Unit? Unit);

public record PreviewItem(
    string Text, string? FoodName, Guid? ProductId, Guid? InventoryItemId, decimal Quantity, Unit Unit, MacroTotals Macros);

public class FoodLog(PantryDbContext db, InventoryService inventory, IClock clock)
{
    private static readonly string[] Separators = ["\n", ",", ";", " and ", " in ", " + "];

    public MealType MealNow() => FoodEntry.MealAt(TimeOnly.FromDateTime(clock.ToLocalTime(clock.UtcNow)));

    public async Task LogAsync(Guid userId, DateOnly date, MealType meal, IReadOnlyList<LogItem> items, CancellationToken ct)
    {
        foreach (var item in items)
        {
            if (item.InventoryItemId is { } itemId)
            {
                await inventory.ConsumeAsync(userId, itemId, item.Quantity, ConsumptionKind.Eaten, meal, date, ct);
                continue;
            }
            var product = item.ProductId is { } id
                ? await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct)
                : await PlainFoodNamedAsync(item.Name ?? "", ct);
            var unit = item.Unit ?? Unit.G;
            db.FoodEntries.Add(new FoodEntry
            {
                UserId = userId, LocalDate = date, MealType = meal, LoggedAt = clock.UtcNow,
                Name = product?.Name ?? item.Name?.Trim() ?? "Food", ProductId = product?.Id, Quantity = item.Quantity, Unit = unit,
                Macros = product is null ? MacroTotals.Unknown : MacroMath.For(product.Per100, item.Quantity, unit, product.GramsPerPiece),
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Reads "2 eggs, 200 g chicken breast" into foods. Food you have at home comes first, so it's taken from there.</summary>
    public async Task<List<PreviewItem>> PreviewAsync(Guid userId, string text, CancellationToken ct)
    {
        var atHome = await db.InventoryItems.AsNoTracking().Include(i => i.Product)
            .Where(i => i.UserId == userId && i.Status == InventoryStatus.Active).OrderBy(i => i.ExpiresOn).ToListAsync(ct);
        var plain = await db.Products.AsNoTracking().Where(p => p.UserId == null && p.LocalName != null).ToListAsync(ct);
        // Foods people added themselves, yours first.
        var own = await db.Products.AsNoTracking().Where(p => p.UserId != null)
            .OrderBy(p => p.UserId != userId).ThenBy(p => p.Id).ToListAsync(ct);

        var parts = text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Where(p => p.Length > 0).Take(30).Select(part =>
        {
            var ingredient = Ingredient.Parse(part);
            bool Fits(Product p) => ingredient.Is(p.Name) || (p.LocalName is { } local && ingredient.Is(local));
            var home = atHome.FirstOrDefault(i => Fits(i.Product));
            var food = home?.Product ?? plain.FirstOrDefault(Fits) ?? own.FirstOrDefault(Fits);

            // No amount given: one piece when we know what a piece weighs, else a 100 g portion.
            var (quantity, unit) = ingredient.Quantity is { } q ? (q, ingredient.Unit!.Value)
                : food?.GramsPerPiece is not null ? (1m, Unit.Pcs) : (100m, Unit.G);
            if (home is not null && home.Unit != unit && !(home.Unit == Unit.G && unit == Unit.Pcs && food?.GramsPerPiece is not null))
                home = null; // can't take millilitres out of a pack counted in pieces
            if (home is not null && home.Unit == Unit.G && unit == Unit.Pcs) (quantity, unit) = (quantity * food!.GramsPerPiece!.Value, Unit.G);

            var macros = food is null ? MacroTotals.Unknown : MacroMath.For(food.Per100, quantity, unit, food.GramsPerPiece);
            return new PreviewItem(part, food?.Name, food?.Id, home?.Id, quantity, unit, macros);
        }).ToList();
    }

    public async Task<bool> RemoveAsync(Guid userId, Guid entryId, CancellationToken ct)
    {
        var entry = await db.FoodEntries.SingleOrDefaultAsync(e => e.Id == entryId && e.UserId == userId, ct);
        if (entry is null) return false;
        // Taking it back from the inventory removes the entry with it.
        if (entry.ConsumptionEventId is { } eventId && await inventory.UndoAsync(userId, eventId, ct)) return true;
        db.FoodEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Saves what you ate at that meal as a favorite. False when nothing was logged there.</summary>
    public async Task<bool> SaveMealAsync(Guid userId, string name, DateOnly date, MealType meal, CancellationToken ct)
    {
        var items = await db.FoodEntries.Where(e => e.UserId == userId && e.LocalDate == date && e.MealType == meal)
            .OrderBy(e => e.LoggedAt).Select(e => new TemplateItem(e.ProductId, e.Name, e.Quantity, e.Unit)).ToListAsync(ct);
        if (items.Count == 0) return false;
        db.MealTemplates.Add(new MealTemplate { UserId = userId, Kind = FavoriteKind.Meal, Name = name.Trim(), Items = items });
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>One food with your usual amount. The same food saved again just gets the new amount.</summary>
    public async Task<MealTemplate> SaveFoodAsync(Guid userId, TemplateItem food, CancellationToken ct)
    {
        var foods = await db.MealTemplates.Where(t => t.UserId == userId && t.Kind == FavoriteKind.Food).ToListAsync(ct);
        var same = foods.FirstOrDefault(t => t.Items is [var only]
            && (food.ProductId is not null ? only.ProductId == food.ProductId : only.ProductId is null && only.Name == food.Name));
        if (same is null) db.MealTemplates.Add(same = new MealTemplate { UserId = userId, Kind = FavoriteKind.Food, Name = food.Name, Items = [food] });
        else (same.Name, same.Items) = (food.Name, [food]);
        await db.SaveChangesAsync(ct);
        return same;
    }

    public async Task<bool> LogTemplateAsync(Guid userId, Guid templateId, DateOnly date, MealType meal, CancellationToken ct)
    {
        var template = await db.MealTemplates.AsNoTracking().SingleOrDefaultAsync(t => t.Id == templateId && t.UserId == userId, ct);
        if (template is null) return false;
        if (template.MealId is { } mealId)
        {
            if (await db.Meals.AsNoTracking().SingleOrDefaultAsync(m => m.Id == mealId, ct) is not { } shared) return false;
            await LogMealAsync(userId, shared, date, meal, 1, ct);
            return true;
        }
        var items = new List<LogItem>();
        foreach (var t in template.Items)
        {
            // From the pack at home that goes off first, when there is one with enough left.
            var home = t.ProductId is null ? null : await db.InventoryItems
                .Where(i => i.UserId == userId && i.Status == InventoryStatus.Active && i.ProductId == t.ProductId && i.Unit == t.Unit)
                .OrderBy(i => i.ExpiresOn).Select(i => (Guid?)i.Id).FirstOrDefaultAsync(ct);
            items.Add(new LogItem(home, home is null ? t.ProductId : null, t.Name, t.Quantity, t.Unit));
        }
        await LogAsync(userId, date, meal, items, ct);
        return true;
    }

    /// <summary>A whole meal as one entry, its nutrition times the portions.</summary>
    public async Task LogMealAsync(Guid userId, Meal shared, DateOnly date, MealType mealType, decimal portions, CancellationToken ct)
    {
        db.FoodEntries.Add(new FoodEntry
        {
            UserId = userId, LocalDate = date, MealType = mealType, LoggedAt = clock.UtcNow, Name = shared.Name,
            WholeMeal = true, MealId = shared.Id, Quantity = portions, Unit = Unit.Pcs, Macros = shared.Macros.Times(portions),
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Changes the amount (and with it the nutrition) or the meal of an entry. Null when there is no such entry.</summary>
    public async Task<EditResult?> EditAsync(Guid userId, Guid entryId, decimal? quantity, MealType? mealType, CancellationToken ct)
    {
        var entry = await db.FoodEntries.SingleOrDefaultAsync(e => e.Id == entryId && e.UserId == userId, ct);
        if (entry is null) return null;
        if (quantity is { } q && q != entry.Quantity)
        {
            // The pantry would have to change too. Removing it puts the food back, then it can be eaten again.
            if (entry.ConsumptionEventId is not null) return EditResult.FromPantry;
            (entry.Macros, entry.Quantity) = (entry.Macros.Times(q / entry.Quantity), q);
        }
        if (mealType is { } m) entry.MealType = m;
        await db.SaveChangesAsync(ct);
        return EditResult.Done;
    }

    public enum EditResult { Done, FromPantry }

    public Task<Product?> PlainFoodNamedAsync(string name, CancellationToken ct)
    {
        var lower = name.Trim().ToLower();
        return db.Products.FirstOrDefaultAsync(p => p.UserId == null && p.LocalName != null
                                                    && (p.Name.ToLower() == lower || p.LocalName.ToLower() == lower), ct);
    }
}
