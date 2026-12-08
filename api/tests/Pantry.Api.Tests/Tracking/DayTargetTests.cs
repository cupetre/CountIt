using System.Net;
using System.Net.Http.Json;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

/// <summary>Protein and calories changed for one day only, such as a cheat day or a long hike.</summary>
public class DayTargetTests : AppTest
{
    // FixedClock: 2 December 2026, 19:00 in Ljubljana.
    private const string Today = "2026-12-02";

    private Task<DaySummary> Day(string date = Today) => GetAsync<DaySummary>($"/api/days/{date}");

    private async Task SetUpTargets()
    {
        (await Client.PutAsJsonAsync("/api/profile", new
        {
            sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Maintain", gymFrequency = "About3",
        })).EnsureSuccessStatusCode();
        (await Client.PostAsJsonAsync("/api/body-metrics", new { date = Today, weightKg = 80 })).EnsureSuccessStatusCode();
    }

    private Task<HttpResponseMessage> SetDay(object body, string date = Today) => Client.PutAsJsonAsync($"/api/days/{date}/target", body);

    [Fact]
    public async Task Changing_a_day_sets_its_protein_and_calories_and_carbs_take_up_the_difference()
    {
        await SetUpTargets();
        var usual = (await Day()).Target!;

        (await SetDay(new { kcal = 3000, proteinG = 180 })).EnsureSuccessStatusCode();

        var day = await Day();
        Assert.True(day.TargetChangedForDay);
        Assert.Equal((3000, 180, usual.FatG), (day.Target!.Kcal, day.Target.ProteinG, day.Target.FatG));
        Assert.Equal((3000 - 180 * 4 - usual.FatG * 9) / 4, day.Target.CarbsG);
        Assert.Equal(3000m, day.Remaining!.Kcal);
    }

    [Fact]
    public async Task Only_that_day_changes()
    {
        await SetUpTargets();
        (await SetDay(new { kcal = 3000, proteinG = 180 })).EnsureSuccessStatusCode();

        var yesterday = await Day("2026-12-01");
        Assert.False(yesterday.TargetChangedForDay);
        Assert.NotEqual(3000, (await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-03")).Target!.Kcal);
    }

    [Fact]
    public async Task Going_back_to_the_usual_targets()
    {
        await SetUpTargets();
        var usual = (await Day()).Target!;
        (await SetDay(new { kcal = 3000, proteinG = 180 })).EnsureSuccessStatusCode();

        (await Client.DeleteAsync($"/api/days/{Today}/target")).EnsureSuccessStatusCode();

        var day = await Day();
        Assert.False(day.TargetChangedForDay);
        Assert.Equal(usual, day.Target);
    }

    [Fact]
    public async Task Changing_it_again_replaces_it_and_gym_does_not_undo_it()
    {
        await SetUpTargets();
        (await SetDay(new { kcal = 3000, proteinG = 180 })).EnsureSuccessStatusCode();
        (await SetDay(new { kcal = 2500, proteinG = 150 })).EnsureSuccessStatusCode();
        (await Client.PutAsJsonAsync($"/api/days/{Today}/training", new { trained = true })).EnsureSuccessStatusCode();

        var day = await Day();
        Assert.Equal((true, 2500, 150), (day.IsTrainingDay, day.Target!.Kcal, day.Target.ProteinG));
    }

    [Fact]
    public async Task Works_without_a_profile_too()
    {
        (await SetDay(new { kcal = 2000, proteinG = 120 })).EnsureSuccessStatusCode();
        var target = (await Day()).Target!;
        Assert.Equal((2000, 120), (target.Kcal, target.ProteinG));
        Assert.True(target.FatG > 0 && target.CarbsG > 0);
    }

    [Theory]
    [InlineData(500, 150)]
    [InlineData(9000, 150)]
    [InlineData(2500, -1)]
    [InlineData(2500, 600)]
    [InlineData(1000, 300)] // protein alone would be more calories than the day
    public async Task Numbers_must_make_sense(int kcal, int proteinG) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await SetDay(new { kcal, proteinG })).StatusCode);

    [Fact]
    public async Task Not_for_days_that_have_not_happened() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await SetDay(new { kcal = 2500, proteinG = 150 }, "2026-12-03")).StatusCode);
}
