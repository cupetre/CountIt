using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Tracking;

public record LogRequest(DateOnly? Date, MealType? MealType, List<LogItem>? Items);
public record PreviewRequest(string? Text);
public record TemplateRequest(string? Name, DateOnly Date, MealType MealType);

public record FoodEntryResponse(Guid Id, MealType MealType, string Name, decimal Quantity, Unit Unit, MacroTotals Macros, bool FromInventory);

public record DaySummary(
    DateOnly Date, bool IsTrainingDay, MacroTargets? Target, MacroTotals Eaten, MacroTotals? Remaining, List<FoodEntryResponse> Entries);

public record MealTemplateResponse(Guid Id, string Name, List<TemplateItem> Items);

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
                entries.ConvertAll(e => new FoodEntryResponse(e.Id, e.MealType, e.Name, e.Quantity, e.Unit, e.Macros, e.ConsumptionEventId is not null))));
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

        group.MapDelete("/food-log/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, CurrentUser user, FoodLog log, CancellationToken ct) =>
            await log.RemoveAsync(user.Id, id, ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        group.MapGet("/meal-templates", async (CurrentUser user, PantryDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await db.MealTemplates.AsNoTracking().Where(t => t.UserId == user.Id).OrderBy(t => t.Name)
                .Select(t => new MealTemplateResponse(t.Id, t.Name, t.Items)).ToListAsync(ct)));

        group.MapPost("/meal-templates", async Task<Results<NoContent, ValidationProblem>> (
            TemplateRequest request, CurrentUser user, FoodLog log, CancellationToken ct) =>
        {
            if (request.Name?.Trim().Length is not (> 0 and <= 100))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Give the meal a name."] });
            await log.SaveTemplateAsync(user.Id, request.Name, request.Date, request.MealType, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/meal-templates/{id:guid}/log", async Task<Results<NoContent, NotFound>> (
            Guid id, MealType? mealType, CurrentUser user, FoodLog log, CancellationToken ct) =>
            await log.LogTemplateAsync(user.Id, id, mealType ?? log.MealNow(), ct) ? TypedResults.NoContent() : TypedResults.NotFound());

        group.MapDelete("/meal-templates/{id:guid}", async (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            await db.MealTemplates.Where(t => t.Id == id && t.UserId == user.Id).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });
    }
}
