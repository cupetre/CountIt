using System.Linq.Expressions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Products;
using Pantry.Api.Tracking;

namespace Pantry.Api.Inventory;

public record InventoryItemResponse(
    Guid Id, Guid ProductId, string Name, string? Brand, FoodCategory Category, decimal QuantityLeft, Unit Unit,
    StorageLocation Location, bool Opened, DateOnly ExpiresOn, int DaysLeft, ExpirySource ExpirySource,
    InventoryStatus Status, DateOnly PurchasedOn, char? NutriScore, decimal? ProteinPer100Kcal);

public record PurchaseResponse(DateOnly Date, string? Store, decimal? Price, decimal Quantity, Unit Unit);

public record InventoryDetailResponse(
    InventoryItemResponse Item, ProductResponse Product, decimal QuantityInitial, decimal? Price, MacroTotals PerPack,
    decimal? ProteinPerEuro, Guid? FavoriteId, IReadOnlyList<PurchaseResponse> Purchases,
    string? FoodAddedBy = null, string? FoodEditedBy = null);

public record ConsumeRequest(decimal Quantity, ConsumptionKind Kind);

public static class InventoryEndpoints
{
    public static void MapInventory(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/inventory").WithTags("Inventory").RequireAuthorization();
        group.AddEndpointFilter(async (ctx, next) =>
        {
            try
            {
                return await next(ctx);
            }
            catch (ItemNotActiveException)
            {
                return TypedResults.Problem("This item is no longer in your inventory.", statusCode: StatusCodes.Status409Conflict);
            }
        });

        group.MapGet("/", async (StorageLocation? location, InventoryStatus? status, CurrentUser user, PantryDbContext db,
            IClock clock, CancellationToken ct) =>
        {
            var wanted = status ?? InventoryStatus.Active;
            return TypedResults.Ok(await ListAsync(db, clock.Today, i =>
                i.UserId == user.Id && i.Status == wanted && (location == null || i.Location == location), ct));
        });

        group.MapGet("/use-soon", async (int? days, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            var until = clock.Today.AddDays(days ?? 3);
            return TypedResults.Ok(await ListAsync(db, clock.Today, i =>
                i.UserId == user.Id && i.Status == InventoryStatus.Active && i.ExpiresOn <= until, ct));
        });

        group.MapGet("/{id:guid}", Get);
        group.MapPost("/", async Task<Results<Created, ValidationProblem>> (
            AddFoodRequest food, CurrentUser user, FoodAdder adder, CancellationToken ct) =>
            food.Errors() is { Count: > 0 } errors
                ? TypedResults.ValidationProblem(errors)
                : TypedResults.Created($"/api/inventory/{await adder.AddAsync(user.Id, food, ct)}"));

        group.MapPatch("/{id:guid}", async Task<Results<NoContent, ValidationProblem>> (
            Guid id, UpdateItemRequest change, CurrentUser user, InventoryService inventory, CancellationToken ct) =>
        {
            if (change.QuantityLeft < 0) return Invalid("quantityLeft", "Can't be negative.");
            await inventory.UpdateAsync(user.Id, id, change, ct);
            return TypedResults.NoContent();
        });

        group.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (
            Guid id, CurrentUser user, InventoryService inventory, CancellationToken ct) =>
            await inventory.RemoveAsync(user.Id, id, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        group.MapDelete("/eaten/{eventId:guid}", async Task<Results<NoContent, NotFound>> (
            Guid eventId, CurrentUser user, InventoryService inventory, CancellationToken ct) =>
            await inventory.UndoAsync(user.Id, eventId, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        group.MapPatch("/{id:guid}/food", async Task<Results<NoContent, NotFound, ValidationProblem>> (
            Guid id, EditFoodRequest change, CurrentUser user, FoodEditor editor, CancellationToken ct) =>
        {
            if (change.Errors() is { Count: > 0 } errors) return TypedResults.ValidationProblem(errors);
            return await editor.EditAsync(user.Id, id, change, ct) ? TypedResults.NoContent() : TypedResults.NotFound();
        });

        group.MapPost("/{id:guid}/consume", async Task<Results<Ok<ConsumeResult>, ValidationProblem>> (
            Guid id, ConsumeRequest request, CurrentUser user, InventoryService inventory, CancellationToken ct) =>
            request.Quantity <= 0
                ? Invalid("quantity", "Must be more than zero.")
                : TypedResults.Ok(await inventory.ConsumeAsync(user.Id, id, request.Quantity, request.Kind, null, null, ct)));
    }

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static async Task<List<InventoryItemResponse>> ListAsync(
        PantryDbContext db, DateOnly today, Expression<Func<InventoryItem, bool>> filter, CancellationToken ct) =>
        (await db.InventoryItems.AsNoTracking().Include(i => i.Product).Where(filter)
            .OrderBy(i => i.ExpiresOn).ThenBy(i => i.Id).ToListAsync(ct))
        .ConvertAll(i => Map(i, today));

    private static InventoryItemResponse Map(InventoryItem i, DateOnly today) =>
        new(i.Id, i.ProductId, i.Product.Name, i.Product.Brand, i.Product.Category, i.QuantityLeft, i.Unit, i.Location,
            i.OpenedOn is not null, i.ExpiresOn, i.ExpiresOn.DayNumber - today.DayNumber, i.ExpirySource, i.Status,
            i.PurchasedOn, i.Product.NutriScore, ProductResponse.ProteinPer100KcalOf(i.Product.Per100));

    private static async Task<Results<Ok<InventoryDetailResponse>, NotFound>> Get(
        Guid id, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct)
    {
        var item = await db.InventoryItems.AsNoTracking().Include(i => i.Product)
            .SingleOrDefaultAsync(i => i.Id == id && i.UserId == user.Id, ct);
        if (item is null) return TypedResults.NotFound();

        var purchases = await (
                from i in db.InventoryItems
                where i.UserId == user.Id && i.ProductId == item.ProductId
                join l in db.ReceiptLines on i.ReceiptLineId equals l.Id into lines
                from l in lines.DefaultIfEmpty()
                join r in db.Receipts on l.ReceiptId equals r.Id into receipts
                from r in receipts.DefaultIfEmpty()
                orderby i.PurchasedOn descending, i.Id descending
                select new PurchaseResponse(i.PurchasedOn, r.Store, i.Price, i.QuantityInitial, i.Unit))
            .Take(5).ToListAsync(ct);
        var favorite = (await db.MealTemplates.AsNoTracking().Where(t => t.UserId == user.Id && t.Kind == FavoriteKind.Food).ToListAsync(ct))
            .FirstOrDefault(t => t.Items is [var only] && only.ProductId == item.ProductId)?.Id;

        // Only the owner is told who added the food to the shared list and who last changed it.
        string? addedBy = null, editedBy = null;
        if (await db.Users.AnyAsync(u => u.Id == user.Id && u.IsOwner, ct))
        {
            var people = new[] { item.Product.UserId, item.Product.EditedBy }.OfType<Guid>().ToList();
            var emails = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email ?? "", ct);
            addedBy = item.Product.UserId is { } a ? emails.GetValueOrDefault(a) : null;
            editedBy = item.Product.EditedBy is { } e ? emails.GetValueOrDefault(e) : null;
        }

        var perPack = MacroMath.For(item.Product.Per100, item.QuantityInitial, item.Unit, item.Product.GramsPerPiece);
        return TypedResults.Ok(new InventoryDetailResponse(Map(item, clock.Today), ProductResponse.From(item.Product),
            item.QuantityInitial, item.Price, perPack,
            item.Price > 0 && !perPack.Incomplete ? decimal.Round(perPack.ProteinG / item.Price.Value, 1) : null,
            favorite, purchases, addedBy, editedBy));
    }
}
