using System.Net;
using System.Net.Http.Json;
using Pantry.Api.Tests.Infrastructure;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class ProfileTests : AppTest
{
    // FixedClock: Wednesday 2 December 2026.
    private static readonly object Me = new
    {
        sex = "Male", birthDate = "2001-12-02", heightCm = 180, activity = "Moderate", goal = "Maintain",
        gymFrequency = "About3",
    };

    private Task<HttpResponseMessage> Trained(string date, bool trained = true) =>
        Client.PutAsJsonAsync($"/api/days/{date}/training", new { trained });

    private Task<HttpResponseMessage> Weigh(decimal weightKg, string? date = null) =>
        Client.PostAsJsonAsync("/api/body-metrics", new { date = date ?? "2026-12-02", weightKg });

    [Fact]
    public async Task Targets_appear_once_profile_and_weight_are_known()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        Assert.Null((await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02")).Target);

        (await Weigh(80)).EnsureSuccessStatusCode();
        var today = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02");
        Assert.Equal((false, 2686), (today.IsTrainingDay, today.Target!.Kcal));
    }

    [Fact]
    public async Task Marking_a_gym_day_gives_it_the_training_targets_and_can_be_taken_back()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        (await Weigh(80)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NoContent, (await Trained("2026-12-02")).StatusCode);
        (await Trained("2026-12-02")).EnsureSuccessStatusCode(); // twice is the same as once
        var today = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02");
        Assert.Equal((true, 2948), (today.IsTrainingDay, today.Target!.Kcal));
        Assert.False((await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-01")).IsTrainingDay);

        (await Trained("2026-12-02", false)).EnsureSuccessStatusCode();
        Assert.False((await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02")).IsTrainingDay);
    }

    [Fact]
    public async Task A_past_day_can_be_marked_but_not_a_future_one()
    {
        (await Trained("2026-11-30")).EnsureSuccessStatusCode();
        Assert.True((await GetAsync<DayTargetsResponse>("/api/targets?date=2026-11-30")).IsTrainingDay);
        Assert.Equal(HttpStatusCode.BadRequest, (await Trained("2026-12-03")).StatusCode);
    }

    [Fact]
    public async Task Gym_days_are_your_own()
    {
        (await Trained("2026-12-02")).EnsureSuccessStatusCode();
        var ana = await InviteAsync("ana@example.com");
        var theirs = await ana.GetFromJsonAsync<DayTargetsResponse>("/api/targets?date=2026-12-02", Json);
        Assert.False(theirs!.IsTrainingDay);
    }

    [Fact]
    public async Task Profile_can_be_read_back()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        var profile = await GetAsync<ProfileResponse>("/api/profile");
        Assert.Equal((Goal.Maintain, GymFrequency.About3), (profile.Goal, profile.GymFrequency));
    }

    [Fact]
    public async Task No_profile_yet_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/api/profile")).StatusCode);

    [Fact]
    public async Task Weighing_twice_a_day_keeps_the_last()
    {
        await Weigh(80);
        await Weigh(79.4m);
        var entries = await GetAsync<List<BodyMetricResponse>>("/api/body-metrics?from=2026-12-01&to=2026-12-31");
        Assert.Equal(79.4m, Assert.Single(entries).WeightKg);
    }

    [Fact]
    public async Task Manual_targets_override_the_calculation_from_that_day()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        await Weigh(80);
        var manual = new { kcal = 2500, proteinG = 180, carbsG = 250, fatG = 80 };
        (await Client.PutAsJsonAsync("/api/targets", new { trainingDay = manual, restDay = manual })).EnsureSuccessStatusCode();
        Assert.Equal(2500, (await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-03")).Target!.Kcal);
    }

    [Theory]
    [InlineData("""{"sex":"Male","birthDate":"2001-12-02","heightCm":20,"activity":"Moderate","goal":"Cut","gymFrequency":"About3"}""")]
    [InlineData("""{"sex":"Male","birthDate":"2025-12-02","heightCm":180,"activity":"Moderate","goal":"Cut","gymFrequency":"About3"}""")]
    public async Task Impossible_profile_is_explained(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PutAsync("/api/profile",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).StatusCode);

    [Fact]
    public async Task Impossible_weight_is_explained() => Assert.Equal(HttpStatusCode.BadRequest, (await Weigh(0)).StatusCode);
}
