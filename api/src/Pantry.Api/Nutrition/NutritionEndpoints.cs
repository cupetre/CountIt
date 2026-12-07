using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Tracking;

public record ProfileRequest(Sex Sex, DateOnly BirthDate, decimal HeightCm, ActivityLevel Activity, Goal Goal, List<DayOfWeek> TrainingDays);

public record ProfileResponse(
    Sex Sex, DateOnly BirthDate, decimal HeightCm, ActivityLevel Activity, Goal Goal, List<DayOfWeek> TrainingDays,
    decimal? LatestWeightKg);

public record BodyMetricRequest(DateOnly Date, decimal WeightKg);
public record BodyMetricResponse(DateOnly Date, decimal WeightKg);
public record DayTargetsResponse(DateOnly Date, bool IsTrainingDay, MacroTargets? Target, TargetsSource? Source);
public record TargetsRequest(MacroTargets TrainingDay, MacroTargets RestDay);

public static class NutritionEndpoints
{
    public static void MapNutrition(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api").WithTags("Nutrition").RequireAuthorization();

        group.MapGet("/profile", async Task<Results<Ok<ProfileResponse>, NotFound>> (CurrentUser user, PantryDbContext db, CancellationToken ct) =>
            await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == user.Id, ct) is { } p
                ? TypedResults.Ok(new ProfileResponse(p.Sex, p.BirthDate, p.HeightCm, p.Activity, p.Goal, p.TrainingDays,
                    await LatestWeightAsync(db, user.Id, ct)))
                : TypedResults.NotFound());

        group.MapPut("/profile", async Task<Results<NoContent, ValidationProblem>> (
            ProfileRequest request, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            var age = clock.Today.Year - request.BirthDate.Year;
            var errors = new Dictionary<string, string[]>();
            if (request.HeightCm is < 100 or > 250) errors["heightCm"] = ["Enter your height in centimetres."];
            if (age is < 14 or > 100) errors["birthDate"] = ["Check your date of birth."];
            if (errors.Count > 0) return TypedResults.ValidationProblem(errors);

            var profile = await db.Profiles.SingleOrDefaultAsync(p => p.UserId == user.Id, ct)
                          ?? db.Profiles.Add(new Profile { UserId = user.Id }).Entity;
            (profile.Sex, profile.BirthDate, profile.HeightCm) = (request.Sex, request.BirthDate, request.HeightCm);
            (profile.Activity, profile.Goal, profile.TrainingDays) = (request.Activity, request.Goal, request.TrainingDays.Distinct().ToList());
            await db.SaveChangesAsync(ct);
            await RecalculateAsync(db, user.Id, clock.Today, onlyIfNone: false, ct);
            return TypedResults.NoContent();
        });

        group.MapPost("/body-metrics", async Task<Results<NoContent, ValidationProblem>> (
            BodyMetricRequest request, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            if (request.WeightKg is < 25 or > 400 || request.Date > clock.Today)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["weightKg"] = ["Check the weight and the date."] });
            var entry = await db.BodyMetrics.SingleOrDefaultAsync(b => b.UserId == user.Id && b.LocalDate == request.Date, ct)
                        ?? db.BodyMetrics.Add(new BodyMetric { UserId = user.Id, LocalDate = request.Date }).Entity;
            entry.WeightKg = decimal.Round(request.WeightKg, 1);
            await db.SaveChangesAsync(ct);
            // The first weight completes the targets. Later ones only show up in the trend and its suggestions.
            await RecalculateAsync(db, user.Id, clock.Today, onlyIfNone: true, ct);
            return TypedResults.NoContent();
        });

        group.MapGet("/body-metrics", async (DateOnly from, DateOnly to, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await db.BodyMetrics.Where(b => b.UserId == user.Id && b.LocalDate >= from && b.LocalDate <= to)
                .OrderBy(b => b.LocalDate).Select(b => new BodyMetricResponse(b.LocalDate, b.WeightKg)).ToListAsync(ct)));

        group.MapGet("/targets", async (DateOnly? date, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
            TypedResults.Ok(await TargetsForAsync(db, user.Id, date ?? clock.Today, ct)));

        group.MapPut("/targets", async Task<Results<NoContent, ValidationProblem>> (
            TargetsRequest request, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            if (new[] { request.TrainingDay, request.RestDay }.Any(t => t.Kcal is < 800 or > 8000 || t.ProteinG < 0 || t.CarbsG < 0 || t.FatG < 0))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["kcal"] = ["Check the numbers."] });
            await SaveTargetsAsync(db, user.Id, clock.Today, new(request.TrainingDay, request.RestDay), TargetsSource.Manual, ct);
            return TypedResults.NoContent();
        });
    }

    public static async Task<DayTargetsResponse> TargetsForAsync(PantryDbContext db, Guid userId, DateOnly date, CancellationToken ct)
    {
        var days = await db.Profiles.Where(p => p.UserId == userId).Select(p => p.TrainingDays).SingleOrDefaultAsync(ct) ?? [];
        var set = await db.TargetsSets.AsNoTracking().Where(t => t.UserId == userId && t.ValidFrom <= date)
            .OrderByDescending(t => t.ValidFrom).FirstOrDefaultAsync(ct);
        var training = days.Contains(date.DayOfWeek);
        return new(date, training, set is null ? null : training ? set.TrainingDay : set.RestDay, set?.Source);
    }

    public static Task<decimal?> LatestWeightAsync(PantryDbContext db, Guid userId, CancellationToken ct) =>
        db.BodyMetrics.Where(b => b.UserId == userId).OrderByDescending(b => b.LocalDate).Select(b => (decimal?)b.WeightKg).FirstOrDefaultAsync(ct);

    private static async Task RecalculateAsync(PantryDbContext db, Guid userId, DateOnly today, bool onlyIfNone, CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == userId, ct);
        var weight = await LatestWeightAsync(db, userId, ct);
        if (profile is null || weight is null) return;
        if (onlyIfNone && await db.TargetsSets.AnyAsync(t => t.UserId == userId, ct)) return;
        await SaveTargetsAsync(db, userId, today, TargetsCalculator.Calculate(profile, weight.Value, today), TargetsSource.Calculated, ct);
    }

    public static async Task SaveTargetsAsync(
        PantryDbContext db, Guid userId, DateOnly today, DailyTargets targets, TargetsSource source, CancellationToken ct)
    {
        // A second change on the same day replaces the first.
        var set = await db.TargetsSets.SingleOrDefaultAsync(t => t.UserId == userId && t.ValidFrom == today, ct)
                  ?? db.TargetsSets.Add(new TargetsSet { UserId = userId, ValidFrom = today, TrainingDay = targets.TrainingDay, RestDay = targets.RestDay }).Entity;
        (set.TrainingDay, set.RestDay, set.Source) = (targets.TrainingDay, targets.RestDay, source);
        await db.SaveChangesAsync(ct);
    }
}
