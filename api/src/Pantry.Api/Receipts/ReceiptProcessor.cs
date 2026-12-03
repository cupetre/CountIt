using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Claude;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public class ReceiptProcessor(
    PantryDbContext db, IImageStore images, IReceiptParser parser, IProductResolver products, ILogger<ReceiptProcessor> log)
{
    public async Task ProcessAsync(Guid receiptId, CancellationToken ct)
    {
        // Only one caller can take a receipt from Uploaded to Parsing, so queueing it twice does nothing.
        var claimed = await db.Receipts.Where(r => r.Id == receiptId && r.Status == ReceiptStatus.Uploaded)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Parsing)
                .SetProperty(r => r.Error, (string?)null), ct);
        if (claimed == 0) return;

        try
        {
            await ReadAsync(await db.Receipts.SingleAsync(r => r.Id == receiptId, ct), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Reading receipt {ReceiptId} failed", receiptId);
            var message = e switch
            {
                ClaudeUnavailableException => "The receipt reader is busy right now. Try again in a minute.",
                ClaudeRequestException or UnreadableImageException => e.Message,
                JsonException => "This receipt couldn't be read. Try a sharper photo.",
                _ => "Something went wrong while reading this receipt.",
            };
            await db.Receipts.Where(r => r.Id == receiptId).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, ReceiptStatus.ParseFailed).SetProperty(r => r.Error, message), ct);
        }
    }

    private async Task ReadAsync(Receipt receipt, CancellationToken ct)
    {
        var file = await images.ReadAsync(receipt.ImagePath, ct);
        var parsed = await parser.ParseAsync(ReceiptImagePreparer.Prepare(file, receipt.MediaType), ct);

        var isDuplicate = await db.Receipts.AnyAsync(r =>
            r.UserId == receipt.UserId && r.Id != receipt.Id && r.Store == parsed.Store
            && r.PurchasedAt == parsed.PurchasedAt && r.Total == parsed.Total
            && (r.Status == ReceiptStatus.Committed || r.Status == ReceiptStatus.Ready || r.Status == ReceiptStatus.NeedsReview), ct);

        var lines = new List<ReceiptLine>();
        foreach (var line in isDuplicate ? [] : parsed.Lines)
        {
            var match = line.IsFood ? await products.ResolveAsync(receipt.UserId, parsed.Store, line, ct) : null;
            lines.Add(new ReceiptLine
            {
                ReceiptId = receipt.Id, Index = lines.Count, RawText = line.RawText, Quantity = line.Quantity, Unit = line.Unit,
                LineTotal = line.LineTotal, IsFood = line.IsFood, Category = line.Category, Confidence = line.Confidence,
                ProductId = match?.ProductId, MatchSource = match?.Source, Confirmed = match?.AutoAccept ?? true,
                Location = ShelfLife.DefaultLocation(line.Category),
            });
        }

        db.AddRange(lines);
        (receipt.Store, receipt.PurchasedAt, receipt.Total) = (parsed.Store, parsed.PurchasedAt, parsed.Total);
        receipt.Status = isDuplicate ? ReceiptStatus.Duplicate
            : lines.All(l => l.Confirmed) ? ReceiptStatus.Ready
            : ReceiptStatus.NeedsReview;
        await db.SaveChangesAsync(ct);
    }
}
