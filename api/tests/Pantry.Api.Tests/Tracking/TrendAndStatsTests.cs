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
    public async Task Spend_groups_by_store()
    {
        await StockUpAsync();
        var stats = await GetAsync<StatsResponse>("/api/stats?from=2026-12-01&to=2026-12-31");
        Assert.Equal(("Lidl", 14.60m), (stats.ByStore.Single().Store, stats.SpentEur));
    }

    private Task Ate(params (int Day, decimal Kcal, decimal Protein, decimal Carbs, decimal Fat)[] days) =>
        InDb(async db =>
        {
            var user = await db.Users.Select(u => u.Id).SingleAsync();
            db.FoodEntries.AddRange(days.Select(d => new FoodEntry
            {
                UserId = user, LocalDate = new(2026, 12, d.Day), Name = "Food", Macros = new(d.Kcal, d.Protein, d.Carbs, d.Fat),
            }));
            return await db.SaveChangesAsync();
        });

    [Fact]
    public async Task Averages_count_only_days_with_food_logged()
    {
        await Ate((2, 1000, 130, 100, 30), (3, 2000, 90, 200, 50));
        var stats = await GetAsync<StatsResponse>("/api/stats?from=2026-12-01&to=2026-12-31");
        Assert.Equal((2, 1500m, 110m, 150m, 40m), (stats.LoggedDays, stats.AvgKcal, stats.AvgProteinG, stats.AvgCarbsG, stats.AvgFatG));
    }

    [Fact]
    public async Task One_day_is_what_you_ate_that_day()
    {
        await Ate((2, 1000, 130, 100, 30), (2, 500, 20, 50, 10), (3, 2000, 90, 200, 50));
        var stats = await GetAsync<StatsResponse>("/api/stats?from=2026-12-02&to=2026-12-02");
        Assert.Equal((1, 1500m, 150m, 150m, 40m), (stats.LoggedDays, stats.AvgKcal, stats.AvgProteinG, stats.AvgCarbsG, stats.AvgFatG));
    }

    [Fact]
    public async Task Your_account_says_when_you_started()
    {
        var me = await GetAsync<Pantry.Api.Auth.MeResponse>("/api/auth/me");
        Assert.Equal(new DateOnly(2026, 12, 2), me.Since); // FixedClock: signed up on 2 December
    }
}

public class SuggestionEndpointTests : AppTest
{
    [Fact]
    public async Task Accepting_a_suggestion_moves_carbs_on_both_days()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Cut", gymFrequency = "LessThan3",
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
