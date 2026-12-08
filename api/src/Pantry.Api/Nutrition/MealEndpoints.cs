using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Tracking;

/// <summary>A product from the food list, or just a name. A name that is a plain food (such as "rice") gets its nutrition.</summary>
public record MealIngredientRequest(Guid? ProductId, string? Name, decimal Quantity, Unit? Unit);
/// <summary>Place (the restaurant a dish comes from) and the English name are optional.</summary>
public record MealRequest(string? Name, List<MealIngredientRequest>? Ingredients, string? Place = null, string? EnglishName = null);
public record MealLogRequest(DateOnly? Date, MealType? MealType, decimal? Portions);
public record MealFromDayRequest(string? Name, DateOnly Date, MealType MealType);

public record MealResponse(
    Guid Id, string Name, string? EnglishName, string? Place, List<MealIngredient> Ingredients, MacroTotals Macros,
    string? AddedBy, string? EditedBy,
    Guid? FavoriteId, int TimesYouHadIt, bool CanDelete);

public record MealPlaceResponse(string Place, int Dishes);

public static class MealEndpoints
{
    private const int MaxIngredients = 30;
    public const decimal HighProteinGrams = 25;
    public const decimal HighProteinShare = 0.25m;

    public static void MapMeals(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/meals").WithTags("Meals").RequireAuthorization();

        // Your favorites first, then the meals you've had most, then by name. Only one place's dishes when asked.
        // High protein: at least 25 g, and at least a quarter of the calories from protein, the most protein per calorie first.
        group.MapGet("", async (string? q, string? place, bool? highProtein, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            var meals = db.Meals.AsNoTracking();
            foreach (var word in TextNormalizer.Fold(q ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                meals = meals.Where(m => m.SearchText.Contains(" " + word));
            if (!string.IsNullOrWhiteSpace(place)) meals = meals.Where(m => m.Place == place);
            if (highProtein == true)
                meals = meals.Where(m => m.Macros.ProteinG >= HighProteinGrams && m.Macros.ProteinG * 4 >= m.Macros.Kcal * HighProteinShare);
            var query = meals.Select(m => new
            {
                Meal = m,
                FavoriteId = db.MealTemplates.Where(t => t.UserId == user.Id && t.MealId == m.Id).Select(t => (Guid?)t.Id).FirstOrDefault(),
                Times = db.FoodEntries.Count(e => e.UserId == user.Id && e.MealId == m.Id),
            });
            var ordered = highProtein == true
                ? query.OrderByDescending(r => r.Meal.Macros.ProteinG / (r.Meal.Macros.Kcal + 1)).ThenBy(r => r.Meal.Name)
                : query.OrderByDescending(r => r.FavoriteId != null).ThenByDescending(r => r.Times).ThenBy(r => r.Meal.Name);
            var rows = await ordered.Take(100).ToListAsync(ct);
            return TypedResults.Ok(await RespondAsync(db, user.Id, rows.ConvertAll(r => new Row(r.Meal, r.FavoriteId, r.Times)), ct));
        });

        // The restaurants that have dishes, to browse by.
        group.MapGet("/places", async (PantryDbContext db, CancellationToken ct) => TypedResults.Ok(await db.Meals.AsNoTracking()
            .Where(m => m.Place != null).GroupBy(m => m.Place!).OrderBy(g => g.Key)
            .Select(g => new MealPlaceResponse(g.Key, g.Count())).ToListAsync(ct)));

        group.MapGet("/{id:guid}", async Task<Results<Ok<MealResponse>, NotFound>> (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
            await OneAsync(db, user.Id, id, ct) is { } meal ? TypedResults.Ok(meal) : TypedResults.NotFound());

        group.MapPost("", async Task<Results<Created<MealResponse>, ValidationProblem>> (
            MealRequest request, CurrentUser user, PantryDbContext db, FoodLog log, IClock clock, CancellationToken ct) =>
        {
            var (name, englishName, place, ingredients, errors) = await ReadAsync(request, db, log, ct);
            if (errors is not null) return TypedResults.ValidationProblem(errors);
            var meal = new Meal { Name = name, Ingredients = [], Macros = MacroTotals.Zero, CreatedBy = user.Id, CreatedAt = clock.UtcNow };
            meal.Fill(name, englishName, place, ingredients);
            db.Meals.Add(meal);
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/meals/{meal.Id}", (await OneAsync(db, user.Id, meal.Id, ct))!);
        });

        // What you ate at one meal of a day becomes a shared meal, and one of your favorites.
        group.MapPost("/from-day", async Task<Results<Created<MealResponse>, ValidationProblem>> (
            MealFromDayRequest request, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            if (request.Name?.Trim() is not { Length: > 0 and <= 100 } name)
                return Invalid("name", "Give the meal a name.");
            var ingredients = await db.FoodEntries.AsNoTracking()
                .Where(e => e.UserId == user.Id && e.LocalDate == request.Date && e.MealType == request.MealType)
                .OrderBy(e => e.LoggedAt).Take(MaxIngredients)
                .Select(e => new MealIngredient(e.ProductId, e.Name, e.Quantity, e.Unit, e.Macros)).ToListAsync(ct);
            if (ingredients.Count == 0) return Invalid("mealType", "Log something for this meal first.");

            var meal = new Meal { Name = name, Ingredients = [], Macros = MacroTotals.Zero, CreatedBy = user.Id, CreatedAt = clock.UtcNow };
            meal.Fill(name, null, null, ingredients);
            db.Meals.Add(meal);
            db.MealTemplates.Add(Favorite(user.Id, meal));
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/meals/{meal.Id}", (await OneAsync(db, user.Id, meal.Id, ct))!);
        });

        // Anyone can correct a meal, like the shared food list. It records who did.
        group.MapPut("/{id:guid}", async Task<Results<NoContent, NotFound, ValidationProblem>> (
            Guid id, MealRequest request, CurrentUser user, PantryDbContext db, FoodLog log, IClock clock, CancellationToken ct) =>
        {
            if (await db.Meals.SingleOrDefaultAsync(m => m.Id == id, ct) is not { } meal) return TypedResults.NotFound();
            var (name, englishName, place, ingredients, errors) = await ReadAsync(request, db, log, ct);
            if (errors is not null) return TypedResults.ValidationProblem(errors);
            meal.Fill(name, englishName, place, ingredients);
            (meal.EditedBy, meal.EditedAt) = (user.Id, clock.UtcNow);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });

        // Only whoever added it, or the owner. What was already logged stays in everyone's log.
        group.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
            Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            if (await db.Meals.SingleOrDefaultAsync(m => m.Id == id, ct) is not { } meal) return TypedResults.NotFound();
            if (!await MayDeleteAsync(db, user.Id, meal, ct))
                return TypedResults.Problem("Only whoever added this meal can delete it.", statusCode: 403);
            db.Meals.Remove(meal);
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/{id:guid}/log", async Task<Results<NoContent, NotFound, ValidationProblem>> (
            Guid id, MealLogRequest request, CurrentUser user, PantryDbContext db, FoodLog log, IClock clock, CancellationToken ct) =>
        {
            var portions = request.Portions ?? 1;
            if (portions is <= 0 or > 20) return Invalid("portions", "Pick how many portions, such as 1 or 0.5.");
            if (await db.Meals.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct) is not { } meal) return TypedResults.NotFound();
            await log.LogMealAsync(user.Id, meal, request.Date ?? clock.Today, request.MealType ?? log.MealNow(), portions, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/{id:guid}/favorite", async Task<Results<NoContent, NotFound>> (
            Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            if (await db.Meals.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, ct) is not { } meal) return TypedResults.NotFound();
            if (!await db.MealTemplates.AnyAsync(t => t.UserId == user.Id && t.MealId == id, ct))
            {
                db.MealTemplates.Add(Favorite(user.Id, meal));
                await db.SaveChangesAsync(ct);
            }
            return TypedResults.NoContent();
        });

        group.MapDelete("/{id:guid}/favorite", async (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            await db.MealTemplates.Where(t => t.UserId == user.Id && t.MealId == id).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });
    }

    private sealed record Row(Meal Meal, Guid? FavoriteId, int Times);

    private static MealTemplate Favorite(Guid userId, Meal meal) => new()
    {
        UserId = userId, Kind = FavoriteKind.Meal, MealId = meal.Id, Name = meal.Name,
        Items = meal.Ingredients.ConvertAll(i => new TemplateItem(i.ProductId, i.Name, i.Quantity, i.Unit)),
    };

    private static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static async Task<bool> MayDeleteAsync(PantryDbContext db, Guid userId, Meal meal, CancellationToken ct) =>
        meal.CreatedBy == userId || await db.Users.AnyAsync(u => u.Id == userId && u.IsOwner, ct);

    private static async Task<MealResponse?> OneAsync(PantryDbContext db, Guid userId, Guid id, CancellationToken ct)
    {
        var rows = await db.Meals.AsNoTracking().Where(m => m.Id == id)
            .Select(m => new Row(m,
                db.MealTemplates.Where(t => t.UserId == userId && t.MealId == m.Id).Select(t => (Guid?)t.Id).FirstOrDefault(),
                db.FoodEntries.Count(e => e.UserId == userId && e.MealId == m.Id)))
            .ToListAsync(ct);
        return rows.Count == 0 ? null : (await RespondAsync(db, userId, rows, ct))[0];
    }

    private static async Task<List<MealResponse>> RespondAsync(PantryDbContext db, Guid userId, List<Row> rows, CancellationToken ct)
    {
        // Only the owner is told who added or last changed a meal. Anyone else just learns whether they may delete it.
        var isOwner = await db.Users.AnyAsync(u => u.Id == userId && u.IsOwner, ct);
        var people = isOwner ? rows.SelectMany(r => new[] { r.Meal.CreatedBy, r.Meal.EditedBy ?? Guid.Empty }).Distinct().ToList() : [];
        var emails = await db.Users.Where(u => people.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Email ?? "", ct);
        return rows.ConvertAll(r => new MealResponse(r.Meal.Id, r.Meal.Name, r.Meal.EnglishName, r.Meal.Place, r.Meal.Ingredients, r.Meal.Macros,
            emails.GetValueOrDefault(r.Meal.CreatedBy), r.Meal.EditedBy is { } e ? emails.GetValueOrDefault(e) : null,
            r.FavoriteId, r.Times, isOwner || r.Meal.CreatedBy == userId));
    }

    /// <summary>Checks the request and works out each ingredient's nutrition.</summary>
    private static async Task<(string Name, string? EnglishName, string? Place, List<MealIngredient> Ingredients, Dictionary<string, string[]>? Errors)> ReadAsync(
        MealRequest request, PantryDbContext db, FoodLog log, CancellationToken ct)
    {
        static (string, string?, string?, List<MealIngredient>, Dictionary<string, string[]>) Fail(string field, string message) =>
            ("", null, null, [], new() { [field] = [message] });

        if (request.Name?.Trim() is not { Length: > 0 and <= 100 } name) return Fail("name", "Give the meal a name.");
        var place = request.Place?.Trim() is { Length: > 0 } p ? p : null;
        if (place is { Length: > 100 }) return Fail("place", "Keep the place under 100 characters.");
        var englishName = request.EnglishName?.Trim() is { Length: > 0 } en && en != name ? en : null;
        if (englishName is { Length: > 100 }) return Fail("englishName", "Keep the English name under 100 characters.");
        if (request.Ingredients is not { Count: > 0 and <= MaxIngredients } items)
            return Fail("ingredients", $"Add between 1 and {MaxIngredients} ingredients.");
        if (items.Any(i => i.Quantity is <= 0 or > 10_000)) return Fail("ingredients", "Every ingredient needs an amount above zero.");
        if (items.Any(i => i.ProductId is null && i.Name?.Trim() is not { Length: > 0 and <= 100 }))
            return Fail("ingredients", "Every ingredient needs a name.");

        var ids = items.Select(i => i.ProductId).OfType<Guid>().Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != ids.Count) return Fail("ingredients", "One of the foods isn't in the food list any more. Pick it again.");

        var ingredients = new List<MealIngredient>();
        foreach (var item in items)
        {
            var unit = item.Unit ?? Unit.G;
            var product = item.ProductId is { } id ? products[id] : await log.PlainFoodNamedAsync(item.Name!, ct);
            ingredients.Add(product is null
                ? new(null, item.Name!.Trim(), item.Quantity, unit, MacroTotals.Unknown)
                : new(product.Id, product.Name, item.Quantity, unit, MacroMath.For(product.Per100, item.Quantity, unit, product.GramsPerPiece)));
        }
        return (name, englishName, place, ingredients, null);
    }
}
