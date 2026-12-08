using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Tracking;

public record LogRequest(DateOnly? Date, MealType? MealType, List<LogItem>? Items);
public record PreviewRequest(string? Text);
public record TemplateRequest(string? Name, DateOnly Date, MealType MealType);

public record FoodEntryResponse(
    Guid Id, MealType MealType, string Name, decimal Quantity, Unit Unit, MacroTotals Macros, bool FromInventory, bool WholeMeal);

public record EditEntryRequest(decimal? Quantity, MealType? MealType);

public record DaySummary(
    DateOnly Date, bool IsTrainingDay, MacroTargets? Target, MacroTotals Eaten, MacroTotals? Remaining, List<FoodEntryResponse> Entries,
    bool TargetChangedForDay);

/// <summary>A log entry to keep as a favorite food, or a food with your usual amount.</summary>
public record FavoriteFoodRequest(Guid? EntryId, Guid? ProductId, decimal? Quantity, Unit? Unit);

/// <summary>Macros are worked out from today's food data, for the whole meal or the usual amount.</summary>
public record FavoriteResponse(Guid Id, string Name, FavoriteKind Kind, List<TemplateItem> Items, MacroTotals Macros)
{
    public static FavoriteResponse From(MealTemplate t, IReadOnlyDictionary<Guid, Products.Product> products) =>
        new(t.Id, t.Name, t.Kind, t.Items, t.Items.Aggregate(MacroTotals.Zero, (sum, i) =>
            sum + (i.ProductId is { } id && products.TryGetValue(id, out var p)
                ? MacroMath.For(p.Per100, i.Quantity, i.Unit, p.GramsPerPiece)
                : MacroTotals.Unknown)));

    public static FavoriteResponse FromMeal(Guid favoriteId, Meal meal) =>
        new(favoriteId, meal.Name, FavoriteKind.Meal,
            meal.Ingredients.ConvertAll(i => new TemplateItem(i.ProductId, i.Name, i.Quantity, i.Unit)), meal.Macros);
}

public static class FoodLogEndpoints
{
    public static void MapFoodLog(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Food log").RequireAuthorization();

        group.MapGet("/days/{date}", async (DateOnly date, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            var entries = await db.FoodEntries.AsNoTracking().Where(e => e.UserId == user.Id && e.LocalDate == date)
                .OrderBy(e => e.LoggedAt).ToListAsync(ct);
            var eaten = entries.Aggregate(MacroTotals.Zero, (sum, e) => sum + e.Macros);
            var targets = await NutritionEndpoints.TargetsForAsync(db, user.Id, date, ct);
            var remaining = targets.Target is { } t
                ? new MacroTotals(t.Kcal - eaten.Kcal, t.ProteinG - eaten.ProteinG, t.CarbsG - eaten.CarbsG, t.FatG - eaten.FatG, eaten.Incomplete)
                : null;
            return TypedResults.Ok(new DaySummary(date, targets.IsTrainingDay, targets.Target, eaten, remaining,
                entries.ConvertAll(e => new FoodEntryResponse(e.Id, e.MealType, e.Name, e.Quantity, e.Unit, e.Macros, e.ConsumptionEventId is not null, e.WholeMeal)),
                targets.ChangedForDay));
        });

        group.MapPost("/food-log", async Task<Results<NoContent, ValidationProblem>> (
            LogRequest request, CurrentUser user, FoodLog log, IClock clock, CancellationToken ct) =>
        {
            if (request.Items is not { Count: > 0 and <= 50 } items || items.Any(i => i.Quantity is <= 0 or > 100_000))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["items"] = ["Add at least one food with an amount."] });
            if (items.Any(i => i.InventoryItemId is null && i.ProductId is null && string.IsNullOrWhiteSpace(i.Name)))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["items"] = ["Every food needs a name."] });
            await log.LogAsync(user.Id, request.Date ?? clock.Today, request.MealType ?? log.MealNow(), items, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/food-log/preview", async (PreviewRequest request, CurrentUser user, FoodLog log, CancellationToken ct) =>
            TypedResults.Ok(request.Text?.Length is > 0 and <= 2000 ? await log.PreviewAsync(user.Id, request.Text, ct) : []));

        group.MapPatch("/food-log/{id:guid}", async Task<Results<NoContent, NotFound, ValidationProblem, ProblemHttpResult>> (
            Guid id, EditEntryRequest request, CurrentUser user, FoodLog log, CancellationToken ct) =>
        {
            if (request.Quantity is <= 0 or > 100_000)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Enter an amount above zero."] });
            return await log.EditAsync(user.Id, id, request.Quantity, request.MealType, ct) switch
            {
                null => TypedResults.NotFound(),
                FoodLog.EditResult.FromPantry => TypedResults.Problem(
                    "This came from your pantry. Remove it, then eat it again from the pantry with the right amount.", statusCode: 409),
                _ => TypedResults.NoContent(),
            };
        });

        group.MapDelete("/food-log/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, CurrentUser user, FoodLog log, CancellationToken ct) =>
            await log.RemoveAsync(user.Id, id, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        group.MapGet("/favorites", async (FavoriteKind? kind, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            var favorites = await db.MealTemplates.AsNoTracking()
                .Where(t => t.UserId == user.Id && (kind == null || t.Kind == kind)).OrderBy(t => t.Kind).ThenBy(t => t.Name).ToListAsync(ct);
            var ids = favorites.SelectMany(f => f.Items).Select(i => i.ProductId).OfType<Guid>().Distinct().ToList();
            var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
            var mealIds = favorites.Select(f => f.MealId).OfType<Guid>().ToList();
            var meals = await db.Meals.AsNoTracking().Where(m => mealIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
            return TypedResults.Ok(favorites
                .Select(f => f.MealId is { } id && meals.TryGetValue(id, out var meal) ? FavoriteResponse.FromMeal(f.Id, meal) : FavoriteResponse.From(f, products))
                .OrderBy(f => f.Kind).ThenBy(f => f.Name).ToList());
        });

        group.MapPost("/favorites/meal", async Task<Results<NoContent, ValidationProblem>> (
            TemplateRequest request, CurrentUser user, FoodLog log, CancellationToken ct) =>
        {
            if (request.Name?.Trim().Length is not (> 0 and <= 100))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Give the meal a name."] });
            return await log.SaveMealAsync(user.Id, request.Name, request.Date, request.MealType, ct)
                ? TypedResults.NoContent()
                : TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["mealType"] = ["Log something for this meal first."] });
        });

        group.MapPost("/favorites/food", async Task<Results<Ok<FavoriteResponse>, NotFound, ValidationProblem>> (
            FavoriteFoodRequest request, CurrentUser user, PantryDbContext db, FoodLog log, CancellationToken ct) =>
        {
            TemplateItem food;
            if (request.EntryId is { } entryId)
            {
                if (await db.FoodEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == entryId && e.UserId == user.Id, ct) is not { } e)
                    return TypedResults.NotFound();
                food = new(e.ProductId, e.Name, e.Quantity, e.Unit);
            }
            else
            {
                if (request is not { ProductId: { } productId, Quantity: > 0 and <= 100_000 and var quantity, Unit: { } unit })
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Say how much you usually have."] });
                if (await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == productId, ct) is not { } p)
                    return TypedResults.NotFound();
                food = new(p.Id, p.Name, quantity, unit);
            }
            var saved = await log.SaveFoodAsync(user.Id, food, ct);
            var products = await db.Products.AsNoTracking().Where(p => p.Id == food.ProductId).ToDictionaryAsync(p => p.Id, ct);
            return TypedResults.Ok(FavoriteResponse.From(saved, products));
        });

        group.MapPost("/favorites/{id:guid}/log", async Task<Results<NoContent, NotFound>> (
            Guid id, DateOnly? date, MealType? mealType, CurrentUser user, FoodLog log, IClock clock, CancellationToken ct) =>
            await log.LogTemplateAsync(user.Id, id, date ?? clock.Today, mealType ?? log.MealNow(), ct)
                ? TypedResults.NoContent()
                : TypedResults.NotFound());

        group.MapDelete("/favorites/{id:guid}", async (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            await db.MealTemplates.Where(t => t.Id == id && t.UserId == user.Id).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });
    }
}
