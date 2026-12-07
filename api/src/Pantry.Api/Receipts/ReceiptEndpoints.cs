using System.Security.Cryptography;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Claude;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public record UploadResponse(Guid Id);
public record ExistingReceiptResponse(Guid ExistingId);
public record ReceiptSummary(Guid Id, string? Store, DateTimeOffset? PurchasedAt, decimal? Total, ReceiptStatus Status);

public record CommitResponse(IReadOnlyList<Guid> InventoryItemIds);

public record EditLineRequest(
    Guid? ProductId, decimal? Quantity, Unit? Unit, StorageLocation? Location, DateOnly? LabelExpiry, bool? IsFood);

public record ReceiptLineResponse(
    Guid Id, string RawText, decimal Quantity, Unit Unit, decimal LineTotal, bool IsFood, FoodCategory Category,
    Guid? ProductId, string? ProductName, string? ProductBrand, MatchSource? MatchSource, bool Confirmed,
    StorageLocation Location, DateOnly? LabelExpiry);

public record ReceiptResponse(
    Guid Id, string? Store, DateTimeOffset? PurchasedAt, decimal? Total, ReceiptStatus Status, string? Error,
    IReadOnlyList<ReceiptLineResponse> Lines);

public static class ReceiptEndpoints
{
    private const long MaxBytes = 15 * 1024 * 1024;

    private static readonly Dictionary<string, string> Extensions = new()
    {
        ["image/jpeg"] = ".jpg", ["image/png"] = ".png", ["image/webp"] = ".webp", ["image/heic"] = ".heic",
        ["application/pdf"] = ".pdf",
    };

    public static void AddReceipts(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<ClaudeOptions>(builder.Configuration.GetSection("Claude"));
        builder.Services.AddHttpClient<IClaudeClient, ClaudeClient>(c =>
        {
            c.BaseAddress = new Uri("https://api.anthropic.com");
            c.Timeout = TimeSpan.FromMinutes(5);
        });
        builder.Services.AddSingleton<IImageStore, FileImageStore>();
        builder.Services.AddSingleton<ReceiptQueue>();
        builder.Services.AddScoped<IReceiptParser, ReceiptParser>();
        builder.Services.AddScoped<ReceiptProcessor>();
        builder.Services.AddScoped<ClaudeAllowance>();
        builder.Services.AddScoped<ReceiptCommitter>();
        builder.Services.AddHostedService<ReceiptWorker>();
    }

    public static void MapReceipts(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/receipts").WithTags("Receipts").RequireAuthorization();
        // The login cookie is SameSite=Strict, so other sites can't post here and no antiforgery token is needed.
        group.MapPost("/", Upload).DisableAntiforgery();
        group.MapGet("/", List);
        group.MapGet("/{id:guid}", Get);
        group.MapPost("/{id:guid}/retry", Retry);
        group.MapPut("/{id:guid}/lines/{lineId:guid}", EditLine);
        group.MapDelete("/{id:guid}", Delete);
        group.MapPost("/{id:guid}/commit", async Task<Results<Ok<CommitResponse>, ProblemHttpResult>>
            (Guid id, CurrentUser user, ReceiptCommitter committer, CancellationToken ct) =>
            await committer.CommitAsync(user.Id, id, ct) is { } items
                ? TypedResults.Ok(new CommitResponse(items))
                : TypedResults.Problem("This receipt can't be added right now.", statusCode: StatusCodes.Status409Conflict));
    }

    private static async Task<Results<Accepted<UploadResponse>, Conflict<ExistingReceiptResponse>, ProblemHttpResult>> Upload(
        IFormFile file, [FromForm] string? text, CurrentUser user, PantryDbContext db, IImageStore images, ReceiptQueue queue, IClock clock,
        CancellationToken ct)
    {
        if (file.Length > MaxBytes)
            return TypedResults.Problem("The file is larger than 15 MB.", statusCode: StatusCodes.Status413PayloadTooLarge);
        if (!Extensions.TryGetValue(file.ContentType, out var ext))
            return TypedResults.Problem("Upload a photo or a PDF.", statusCode: StatusCodes.Status415UnsupportedMediaType);

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var data = buffer.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(data));

        text = text?.Length is > 0 and <= 20_000 ? text : null;
        if (await FindByHash(db, user.Id, hash, ct) is { } existing)
        {
            // Reading it failed before. Sending it again means: try again.
            var again = await db.Receipts.Where(r => r.Id == existing && r.Status == ReceiptStatus.ParseFailed)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Uploaded).SetProperty(r => r.Text, text), ct);
            if (again == 0) return TypedResults.Conflict(new ExistingReceiptResponse(existing));
            queue.Enqueue(existing);
            return TypedResults.Accepted($"/api/receipts/{existing}", new UploadResponse(existing));
        }

        var receipt = new Receipt
        {
            UserId = user.Id, ImagePath = await images.SaveAsync(user.Id, data, ext, ct), MediaType = file.ContentType,
            ContentHash = hash, Status = ReceiptStatus.Uploaded, UploadedAt = clock.UtcNow,
            Text = text,
        };
        db.Receipts.Add(receipt);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Sent twice at the same moment: the unique index let only one in.
            await images.DeleteAsync(receipt.ImagePath, ct);
            if (await FindByHash(db, user.Id, hash, ct) is { } winner)
                return TypedResults.Conflict(new ExistingReceiptResponse(winner));
            throw;
        }
        queue.Enqueue(receipt.Id);
        return TypedResults.Accepted($"/api/receipts/{receipt.Id}", new UploadResponse(receipt.Id));
    }

    /// <summary>Removes a receipt and its picture. Food it already added stays in the inventory.</summary>
    private static async Task<Results<NoContent, NotFound>> Delete(
        Guid id, CurrentUser user, PantryDbContext db, IImageStore images, CancellationToken ct)
    {
        var receipt = await db.Receipts.SingleOrDefaultAsync(r => r.Id == id && r.UserId == user.Id, ct);
        if (receipt is null) return TypedResults.NotFound();

        var lines = db.ReceiptLines.Where(l => l.ReceiptId == id).Select(l => l.Id);
        await db.InventoryItems.Where(i => i.ReceiptLineId != null && lines.Contains(i.ReceiptLineId.Value))
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ReceiptLineId, (Guid?)null), ct);
        await db.ReceiptLines.Where(l => l.ReceiptId == id).ExecuteDeleteAsync(ct);
        db.Receipts.Remove(receipt);
        await db.SaveChangesAsync(ct);
        try
        {
            await images.DeleteAsync(receipt.ImagePath, ct);
        }
        catch (IOException)
        {
            // Already gone, for example after it was added to the inventory.
        }
        return TypedResults.NoContent();
    }

    private static Task<Guid?> FindByHash(PantryDbContext db, Guid userId, string hash, CancellationToken ct) =>
        db.Receipts.Where(r => r.UserId == userId && r.ContentHash == hash).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct);

    private static async Task<Ok<List<ReceiptSummary>>> List(
        ReceiptStatus? status, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        TypedResults.Ok(await db.Receipts
            .Where(r => r.UserId == user.Id && (status == null || r.Status == status))
            .OrderByDescending(r => r.UploadedAt)
            .Select(r => new ReceiptSummary(r.Id, r.Store, r.PurchasedAt, r.Total, r.Status))
            .ToListAsync(ct));

    private static async Task<Results<Ok<ReceiptResponse>, NotFound>> Get(
        Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        await db.Receipts.Where(r => r.Id == id && r.UserId == user.Id)
            .Select(r => new ReceiptResponse(r.Id, r.Store, r.PurchasedAt, r.Total, r.Status, r.Error,
                r.Lines.OrderBy(l => l.Index).Select(l => new ReceiptLineResponse(l.Id, l.RawText, l.Quantity, l.Unit,
                    l.LineTotal, l.IsFood, l.Category, l.ProductId, l.Product!.Name, l.Product.Brand, l.MatchSource,
                    l.Confirmed, l.Location, l.LabelExpiry)).ToList()))
            .SingleOrDefaultAsync(ct) is { } receipt
            ? TypedResults.Ok(receipt)
            : TypedResults.NotFound();

    private static async Task<Results<Accepted, Conflict>> Retry(
        Guid id, CurrentUser user, PantryDbContext db, ReceiptQueue queue, CancellationToken ct)
    {
        var requeued = await db.Receipts
            .Where(r => r.Id == id && r.UserId == user.Id && r.Status == ReceiptStatus.ParseFailed)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Uploaded), ct);
        if (requeued == 0) return TypedResults.Conflict();
        queue.Enqueue(id);
        return TypedResults.Accepted($"/api/receipts/{id}");
    }

    /// <summary>Saves the changes, if any, and marks the line as confirmed.</summary>
    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> EditLine(
        Guid id, Guid lineId, EditLineRequest change, CurrentUser user, PantryDbContext db, CancellationToken ct)
    {
        var receipt = await db.Receipts.Include(r => r.Lines.Where(l => l.Id == lineId))
            .SingleOrDefaultAsync(r => r.Id == id && r.UserId == user.Id, ct);
        if (receipt?.Lines.SingleOrDefault() is not { } line) return TypedResults.NotFound();
        if (receipt.Status is not (ReceiptStatus.Ready or ReceiptStatus.NeedsReview))
            return TypedResults.Problem("This receipt can't be changed anymore.", statusCode: StatusCodes.Status409Conflict);
        if (change.Quantity <= 0)
            return TypedResults.Problem("The quantity must be more than zero.", statusCode: StatusCodes.Status400BadRequest);
        if (change.ProductId is { } productId && !await db.Products.AnyAsync(p => p.Id == productId, ct))
            return TypedResults.NotFound();

        line.ProductId = change.ProductId ?? line.ProductId;
        line.Quantity = change.Quantity ?? line.Quantity;
        line.Unit = change.Unit ?? line.Unit;
        line.Location = change.Location ?? line.Location;
        line.LabelExpiry = change.LabelExpiry ?? line.LabelExpiry;
        line.IsFood = change.IsFood ?? line.IsFood;
        if (line is { IsFood: true, ProductId: null })
            return TypedResults.Problem("Pick a product first.", statusCode: StatusCodes.Status400BadRequest);

        line.Confirmed = true;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }
}
