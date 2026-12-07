using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Inventory;
using Pantry.Api.Receipts;
using Pantry.Api.Tracking;

namespace Pantry.Api.Stats;

public record StoreSpend(string Store, decimal Eur);

public record StatsResponse(
    decimal SpentEur, IReadOnlyList<StoreSpend> ByStore, decimal WastedEur, int WastedItems, int LoggedDays, int ProteinHitDays,
    decimal AvgKcal, decimal AvgProteinG);

public static class StatsEndpoints
{
    public static void MapStats(this IEndpointRouteBuilder app) =>
        app.MapGroup("/api").WithTags("Stats").RequireAuthorization()
            .MapGet("/stats", async (DateOnly from, DateOnly to, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
            {
                var receipts = (await db.Receipts.AsNoTracking()
                        .Where(r => r.UserId == user.Id && r.Status == ReceiptStatus.Committed && r.PurchasedAt != null)
                        .Select(r => new { r.Store, r.Total, r.PurchasedAt }).ToListAsync(ct))
                    .Where(r => clock.ToLocalDate(r.PurchasedAt!.Value) is var d && d >= from && d <= to).ToList();

                // Throwing out half a 4 € pack wastes 2 €.
                var wasted = await db.ConsumptionEvents.AsNoTracking()
                    .Where(e => e.UserId == user.Id && e.Kind == ConsumptionKind.Wasted && e.LocalDate >= from && e.LocalDate <= to)
                    .Join(db.InventoryItems, e => e.InventoryItemId, i => i.Id, (e, i) => new { e.Quantity, i.Price, i.QuantityInitial })
                    .ToListAsync(ct);

                var days = (await db.FoodEntries.AsNoTracking().Where(f => f.UserId == user.Id && f.LocalDate >= from && f.LocalDate <= to)
                        .Select(f => new { f.LocalDate, f.Macros }).ToListAsync(ct))
                    .GroupBy(f => f.LocalDate).Select(g => (Date: g.Key, Kcal: g.Sum(f => f.Macros.Kcal), Protein: g.Sum(f => f.Macros.ProteinG)))
                    .ToList();
                var hits = 0;
                foreach (var day in days)
                    if ((await NutritionEndpoints.TargetsForAsync(db, user.Id, day.Date, ct)).Target is { } target && day.Protein >= 0.9m * target.ProteinG)
                        hits++;

                return TypedResults.Ok(new StatsResponse(
                    receipts.Sum(r => r.Total ?? 0),
                    receipts.GroupBy(r => r.Store ?? "Other").Select(g => new StoreSpend(g.Key, g.Sum(r => r.Total ?? 0))).OrderByDescending(s => s.Eur).ToList(),
                    decimal.Round(wasted.Sum(w => w.QuantityInitial > 0 ? (w.Price ?? 0) * w.Quantity / w.QuantityInitial : 0), 2, MidpointRounding.AwayFromZero),
                    wasted.Count, days.Count, hits,
                    days.Count == 0 ? 0 : decimal.Round(days.Average(d => d.Kcal)), days.Count == 0 ? 0 : decimal.Round(days.Average(d => d.Protein))));
            });
}
