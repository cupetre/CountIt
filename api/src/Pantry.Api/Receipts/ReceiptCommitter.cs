using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

/// <summary>Turns a reviewed receipt into inventory and remembers what each receipt text meant.</summary>
public class ReceiptCommitter(
    PantryDbContext db, IImageStore images, IClock clock, IConfiguration config, ILogger<ReceiptCommitter> log)
{
    /// <returns>The new item ids, or null when the receipt isn't ready to be added.</returns>
    public async Task<List<Guid>?> CommitAsync(Guid userId, Guid receiptId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The status change is the lock: of two taps at once, only one gets past this line.
        var claimed = await db.Receipts
            .Where(r => r.Id == receiptId && r.UserId == userId
                        && (r.Status == ReceiptStatus.Ready || r.Status == ReceiptStatus.NeedsReview)
                        && r.Lines.All(l => !l.IsFood || (l.Confirmed && l.ProductId != null)))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Committed), ct);
        if (claimed == 0) return null;

        var receipt = await db.Receipts.Include(r => r.Lines).SingleAsync(r => r.Id == receiptId, ct);
        var purchasedOn = clock.ToLocalDate(receipt.PurchasedAt!.Value);
        var food = receipt.Lines.Where(l => l.IsFood).OrderBy(l => l.Index).ToList();

        var items = food.ConvertAll(line => new InventoryItem
        {
            UserId = userId, ProductId = line.ProductId!.Value, ReceiptLineId = line.Id, QuantityInitial = line.Quantity,
            QuantityLeft = line.Quantity, Unit = line.Unit, Location = line.Location, PurchasedOn = purchasedOn,
            ExpiresOn = line.LabelExpiry ?? ShelfLife.ExpiresOn(purchasedOn, line.Category, line.Location, opened: false),
            ExpirySource = line.LabelExpiry is null ? ExpirySource.Estimate : ExpirySource.Label,
            Price = line.LineTotal,
        });
        db.InventoryItems.AddRange(items);
        await RememberNamesAsync(userId, receipt.Store!, food, ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await DeleteImageAsync(receipt, ct);
        return items.ConvertAll(i => i.Id);
    }

    private async Task RememberNamesAsync(Guid userId, string store, List<ReceiptLine> food, CancellationToken ct)
    {
        // Shared by everyone who shops there: one person teaches the app what "MLEKO 3.5%" is, and everyone gets it.
        var known = await db.ProductAliases.Where(a => a.Store == store)
            .ToDictionaryAsync(a => a.RawFolded, ct);
        foreach (var line in food)
        {
            var folded = TextNormalizer.Fold(line.RawText);
            if (known.TryGetValue(folded, out var alias)) alias.ProductId = line.ProductId!.Value;
            else
                db.ProductAliases.Add(known[folded] = new ProductAlias
                {
                    UserId = userId, Store = store, RawFolded = folded, ProductId = line.ProductId!.Value,
                });
        }
    }

    private async Task DeleteImageAsync(Receipt receipt, CancellationToken ct)
    {
        if (!config.GetValue("Storage:DeleteAfterCommit", true)) return;
        try
        {
            await images.DeleteAsync(receipt.ImagePath, ct);
        }
        catch (IOException e)
        {
            log.LogWarning(e, "Could not delete the image of receipt {ReceiptId}", receipt.Id);
        }
    }
}
