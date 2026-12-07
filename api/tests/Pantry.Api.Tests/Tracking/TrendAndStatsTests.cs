using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Stats;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class WeightTrendTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private static List<BodyMetric> Days(params (int DaysAgo, decimal Kg)[] days) =>
        days.Select(d => new BodyMetric { LocalDate = Today.AddDays(-d.DaysAgo), WeightKg = d.Kg }).ToList();

    [Fact]
    public void Trend_needs_4_entries_per_window() =>
        Assert.Null(WeightTrend.WeeklyChangeKg(Days((0, 80), (1, 80), (2, 80), (7, 81), (8, 81), (9, 81), (10, 81)), Today));

    [Fact]
    public void Trend_is_difference_of_7_day_averages() =>
        Assert.Equal(-0.5m, WeightTrend.WeeklyChangeKg(
            Days((0, 79.4m), (2, 79.6m), (4, 79.5m), (6, 79.5m), (7, 80), (9, 80), (11, 80), (13, 80)), Today));

    [Theory]
    [InlineData(Goal.Cut, -0.2, -150)]       // 80 kg should lose 0.4 to 0.8 kg a week
    [InlineData(Goal.Cut, -1.0, 150)]
    [InlineData(Goal.Cut, -0.6, null)]
    [InlineData(Goal.LeanBulk, 0.3, null)]  // 0.2 to 0.4 kg a week
    [InlineData(Goal.LeanBulk, 0.0, 150)]
    [InlineData(Goal.Maintain, 0.5, -150)]  // within 0.2 kg either way
    public void Suggestion_follows_the_goal_rate(Goal goal, double change, int? delta) =>
        Assert.Equal(delta, TargetsAdjuster.Suggest(goal, 80, (decimal)change, Today.AddDays(-20), Today)?.KcalDelta);

    [Fact]
    public void No_suggestion_within_14_days_of_last_change() =>
        Assert.Null(TargetsAdjuster.Suggest(Goal.Cut, 80, -0.1m, Today.AddDays(-10), Today));
}

public class StatsTests : AppTest
{
    [Fact]
    public async Task Spend_groups_by_store_and_waste_is_prorated()
    {
        var chicken = (await StockUpAsync()).Single(i => i.Name == "Chicken breast"); // 534 g for 5.33 €
        (await Client.PostAsJsonAsync($"/api/inventory/{chicken.Id}/consume", new { quantity = 267, kind = "Wasted" })).EnsureSuccessStatusCode();

        var stats = await GetAsync<StatsResponse>("/api/stats?from=2026-12-01&to=2026-12-31");
        Assert.Equal(("Lidl", 14.60m), (stats.ByStore.Single().Store, stats.SpentEur));
        Assert.Equal((2.67m, 1), (stats.WastedEur, stats.WastedItems)); // half of 5.33 €
    }

    [Fact]
    public async Task Protein_hit_requires_90_percent()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Maintain", trainingDays = Array.Empty<string>(),
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync("/api/body-metrics", new { date = "2026-12-01", weightKg = 80 })).EnsureSuccessStatusCode(); // 144 g protein

        await InDb(async db =>
        {
            var user = await db.Users.Select(u => u.Id).SingleAsync();
            FoodEntry Ate(int day, decimal protein) => new()
            {
                UserId = user, LocalDate = new(2026, 12, day), Name = "Food", Macros = new(1000, protein, 0, 0),
            };
            db.FoodEntries.AddRange(Ate(2, 130), Ate(3, 129)); // 130 is 90% of 144, 129 isn't
            return await db.SaveChangesAsync();
        });

        var stats = await GetAsync<StatsResponse>("/api/stats?from=2026-12-01&to=2026-12-31");
        Assert.Equal((2, 1, 1000m), (stats.LoggedDays, stats.ProteinHitDays, stats.AvgKcal));
    }
}

public class SuggestionEndpointTests : AppTest
{
    [Fact]
    public async Task Accepting_a_suggestion_moves_carbs_on_both_days()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Cut", trainingDays = new[] { "Monday" },
        })).EnsureSuccessStatusCode();
        // Weigh in every day for two weeks, losing only 0.1 kg a week.
        for (var day = 0; day < 14; day++)
            (await Client.PostAsJsonAsync("/api/body-metrics", new { date = new DateOnly(2026, 11, 18).AddDays(day), weightKg = 80m - day * 0.1m / 7 })).EnsureSuccessStatusCode();
        await InDb(db => db.TargetsSets.ExecuteUpdateAsync(s => s.SetProperty(t => t.ValidFrom, new DateOnly(2026, 11, 1))));
        var before = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02");

        var suggestion = await GetAsync<SuggestionResponse>("/api/targets/suggestion");
        Assert.Equal(-150, suggestion.KcalDelta);
        (await Client.PostAsync("/api/targets/suggestion/accept", null)).EnsureSuccessStatusCode();

        var after = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02");
        Assert.Equal((before.Target!.Kcal - 150, before.Target.CarbsG - 38, TargetsSource.AutoAdjusted),
            (after.Target!.Kcal, after.Target.CarbsG, after.Source));
        Assert.Equal(HttpStatusCode.NoContent, (await Client.GetAsync("/api/targets/suggestion")).StatusCode); // changed today
    }
}
