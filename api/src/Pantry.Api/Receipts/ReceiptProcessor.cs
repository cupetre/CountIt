using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public class ReceiptProcessor(
    PantryDbContext db, IImageStore images, IReceiptParser parser, IProductResolver products,
    IOptions<ClaudeOptions> claude, ClaudeAllowance allowance, ILogger<ReceiptProcessor> log)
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
                ClaudeRequestException or UnreadableImageException or AllowanceUsedUpException => e.Message,
                JsonException => "This receipt couldn't be read. Try a sharper photo.",
                _ => "Something went wrong while reading this receipt.",
            };
            await db.Receipts.Where(r => r.Id == receiptId).ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, ReceiptStatus.ParseFailed).SetProperty(r => r.Error, message)
                .SetProperty(r => r.Text, (string?)null), ct);
        }
    }

    /// <summary>Claude understands abbreviations, so it goes first when there is a key. The free reader covers the rest.</summary>
    private async Task<ParsedReceipt> ParseAsync(Receipt receipt, CancellationToken ct)
    {
        var fromText = receipt.Text is { } text ? ReceiptTextReader.Read(text, receipt.UploadedAt) : null;
        if (fromText is not null && string.IsNullOrEmpty(claude.Value.ApiKey)) return fromText;
        if (!string.IsNullOrEmpty(claude.Value.ApiKey) && !await allowance.TryUseAsync(receipt.UserId, ct))
            return fromText ?? throw new AllowanceUsedUpException(ClaudeAllowance.UsedUp(allowance.DailyLimit));
        try
        {
            var file = await images.ReadAsync(receipt.ImagePath, ct);
            return await parser.ParseAsync(ReceiptImagePreparer.Prepare(file, receipt.MediaType), ct);
        }
        catch (Exception e) when (fromText is not null && !ct.IsCancellationRequested)
        {
            log.LogWarning(e, "Claude could not read receipt {ReceiptId}, using its text instead", receipt.Id);
            return fromText;
        }
    }

    private async Task ReadAsync(Receipt receipt, CancellationToken ct)
    {
        var parsed = await ParseAsync(receipt, ct);

        var isDuplicate = await db.Receipts.AnyAsync(r =>
            r.UserId == receipt.UserId && r.Id != receipt.Id && r.Store == parsed.Store
            && r.PurchasedAt == parsed.PurchasedAt && r.Total == parsed.Total
            && (r.Status == ReceiptStatus.Committed || r.Status == ReceiptStatus.Ready || r.Status == ReceiptStatus.NeedsReview), ct);

        var lines = new List<ReceiptLine>();
        foreach (var line in isDuplicate ? [] : parsed.Lines)
        {
            var match = line.IsFood ? await products.ResolveAsync(receipt.UserId, parsed.Store, line, ct) : null;
            var (quantity, unit) = (line.Quantity, line.Unit);
            // "2 pieces" of a product sold in 400 g packs is 800 g.
            if (unit == Unit.Pcs && match is not null
                && await db.Products.FindAsync([match.ProductId], ct) is { PackAmount: { } pack, PackUnit: { } packUnit })
                (quantity, unit) = (quantity * pack, packUnit);
            lines.Add(new ReceiptLine
            {
                ReceiptId = receipt.Id, Index = lines.Count, RawText = line.RawText, Quantity = quantity, Unit = unit,
                LineTotal = line.LineTotal, IsFood = line.IsFood, Category = line.Category, Confidence = line.Confidence,
                ProductId = match?.ProductId, MatchSource = match?.Source, Confirmed = match?.AutoAccept ?? true,
                Location = ShelfLife.DefaultLocation(line.Category),
            });
        }

        await db.ReceiptLines.Where(l => l.ReceiptId == receipt.Id).ExecuteDeleteAsync(ct); // from an earlier reading
        db.AddRange(lines);
        receipt.Text = null;
        (receipt.Store, receipt.PurchasedAt, receipt.Total) = (parsed.Store, parsed.PurchasedAt, parsed.Total);
        receipt.Status = isDuplicate ? ReceiptStatus.Duplicate
            : lines.All(l => l.Confirmed) ? ReceiptStatus.Ready
            : ReceiptStatus.NeedsReview;
        await db.SaveChangesAsync(ct);
    }
}

public class AllowanceUsedUpException(string message) : Exception(message);
