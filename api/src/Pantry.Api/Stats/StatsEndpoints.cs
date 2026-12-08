using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Receipts;
using Pantry.Api.Tracking;

namespace Pantry.Api.Stats;

public record StoreSpend(string Store, decimal Eur);

/// <summary>
/// What you spent and what an average logged day looks like. No scores: a day off isn't counted against anyone.
/// For a single day the averages are simply what you ate that day.
/// </summary>
public record StatsResponse(
    decimal SpentEur, IReadOnlyList<StoreSpend> ByStore, int LoggedDays, decimal AvgKcal, decimal AvgProteinG, decimal AvgCarbsG, decimal AvgFatG);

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

                var days = (await db.FoodEntries.AsNoTracking().Where(f => f.UserId == user.Id && f.LocalDate >= from && f.LocalDate <= to)
                        .Select(f => new { f.LocalDate, f.Macros }).ToListAsync(ct))
                    .GroupBy(f => f.LocalDate)
                    .Select(g => new MacroTotals(g.Sum(f => f.Macros.Kcal), g.Sum(f => f.Macros.ProteinG), g.Sum(f => f.Macros.CarbsG), g.Sum(f => f.Macros.FatG)))
                    .ToList();
                decimal Avg(Func<MacroTotals, decimal> pick) => days.Count == 0 ? 0 : decimal.Round(days.Average(pick));

                return TypedResults.Ok(new StatsResponse(
                    receipts.Sum(r => r.Total ?? 0),
                    receipts.GroupBy(r => r.Store ?? "Other").Select(g => new StoreSpend(g.Key, g.Sum(r => r.Total ?? 0))).OrderByDescending(s => s.Eur).ToList(),
                    days.Count, Avg(d => d.Kcal), Avg(d => d.ProteinG), Avg(d => d.CarbsG), Avg(d => d.FatG)));
            });
}
