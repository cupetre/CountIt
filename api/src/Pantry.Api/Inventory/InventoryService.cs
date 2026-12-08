using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Tracking;

namespace Pantry.Api.Inventory;

public record ConsumeResult(decimal QuantityLeft, InventoryStatus Status, Guid EventId);

public record UpdateItemRequest(StorageLocation? Location, bool? Opened, DateOnly? LabelExpiry, decimal? QuantityLeft);

/// <summary>The item is already finished or thrown out, or was changed at the same moment.</summary>
public class ItemNotActiveException : Exception;

public class InventoryService(PantryDbContext db, IClock clock)
{
    /// <summary>Eating also lands in the food log, for the meal given or the one of this hour.</summary>
    public async Task<ConsumeResult> ConsumeAsync(
        Guid userId, Guid itemId, decimal quantity, ConsumptionKind kind, MealType? meal, DateOnly? date, CancellationToken ct)
    {
        var item = await FindActiveAsync(userId, itemId, ct);

        var before = item.QuantityLeft;
        item.QuantityLeft = kind == ConsumptionKind.Wasted ? 0 : Math.Max(0, item.QuantityLeft - quantity);
        if (kind == ConsumptionKind.Wasted) item.Status = InventoryStatus.Wasted;
        else if (item.QuantityLeft == 0) item.Status = InventoryStatus.Finished;

        var used = new ConsumptionEvent
        {
            UserId = userId, InventoryItemId = item.Id, ProductId = item.ProductId, Quantity = quantity, QuantityTaken = before - item.QuantityLeft, Unit = item.Unit,
            Kind = kind, At = clock.UtcNow, LocalDate = clock.Today,
        };
        db.ConsumptionEvents.Add(used);
        if (kind == ConsumptionKind.Eaten)
            db.FoodEntries.Add(new FoodEntry
            {
                UserId = userId, LocalDate = date ?? clock.Today, LoggedAt = clock.UtcNow, ConsumptionEventId = used.Id,
                MealType = meal ?? FoodEntry.MealAt(TimeOnly.FromDateTime(clock.ToLocalTime(clock.UtcNow))),
                Name = item.Product.Name, ProductId = item.ProductId, Quantity = quantity, Unit = item.Unit,
                Macros = MacroMath.For(item.Product.Per100, quantity, item.Unit, item.Product.GramsPerPiece),
            });
        await SaveAsync(ct);
        return new(item.QuantityLeft, item.Status, used.Id);
    }

    /// <summary>Puts back what was eaten or thrown out. False when there is nothing to undo.</summary>
    public async Task<bool> UndoAsync(Guid userId, Guid eventId, CancellationToken ct)
    {
        var used = await db.ConsumptionEvents.SingleOrDefaultAsync(e => e.Id == eventId && e.UserId == userId, ct);
        if (used is null) return false;
        if (used.InventoryItemId is { } itemId && await db.InventoryItems.SingleOrDefaultAsync(i => i.Id == itemId, ct) is { } item)
        {
            item.QuantityLeft += used.QuantityTaken;
            if (item.QuantityLeft > 0) item.Status = InventoryStatus.Active;
        }
        db.ConsumptionEvents.Remove(used);
        await SaveAsync(ct);
        return true;
    }

    /// <summary>
    /// Takes the item out as if it was never added: not eaten, not wasted. What was already eaten from it stays in the
    /// food log. False when there is no such item of yours.
    /// </summary>
    public async Task<bool> RemoveAsync(Guid userId, Guid itemId, CancellationToken ct)
    {
        if (!await db.InventoryItems.AnyAsync(i => i.Id == itemId && i.UserId == userId, ct)) return false;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.ConsumptionEvents.Where(e => e.InventoryItemId == itemId)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.InventoryItemId, (Guid?)null), ct);
        await db.InventoryItems.Where(i => i.Id == itemId && i.UserId == userId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    public async Task UpdateAsync(Guid userId, Guid itemId, UpdateItemRequest change, CancellationToken ct)
    {
        var item = await FindActiveAsync(userId, itemId, ct);

        if (change.QuantityLeft is { } left)
        {
            item.QuantityLeft = left;
            if (left == 0) item.Status = InventoryStatus.Finished;
        }

        var opening = change.Opened == true && item.OpenedOn is null;
        if (opening) item.OpenedOn = clock.Today;
        var from = item.Location;
        item.Location = change.Location ?? from;

        if (change.LabelExpiry is { } label)
            (item.ExpiresOn, item.ExpirySource) = (label, ExpirySource.Label);
        else if (opening || item.Location != from)
            Reestimate(item, opening, from);

        await SaveAsync(ct);
    }

    private void Reestimate(InventoryItem item, bool opening, StorageLocation from)
    {
        var estimate = ShelfLife.ExpiresOn(clock.Today, item.Product.Category, item.Location, item.OpenedOn is not null);
        var freezing = item.Location == StorageLocation.Freezer && from != StorageLocation.Freezer;
        var thawing = from == StorageLocation.Freezer && item.Location != StorageLocation.Freezer;

        // A label date is for a closed package kept as intended. It says nothing about opened or thawed food.
        var labelStillCounts = item.ExpirySource == ExpirySource.Label && !opening && !thawing;
        if (freezing || (estimate < item.ExpiresOn && !labelStillCounts))
            (item.ExpiresOn, item.ExpirySource) = (estimate, ExpirySource.Estimate);
    }

    private async Task<InventoryItem> FindActiveAsync(Guid userId, Guid itemId, CancellationToken ct) =>
        await db.InventoryItems.Include(i => i.Product)
            .SingleOrDefaultAsync(i => i.Id == itemId && i.UserId == userId && i.Status == InventoryStatus.Active, ct)
        ?? throw new ItemNotActiveException();

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ItemNotActiveException();
        }
    }
}
