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
        trainingDays = new[] { "Monday", "Tuesday", "Thursday", "Friday" },
    };

    private Task<HttpResponseMessage> Weigh(decimal weightKg, string? date = null) =>
        Client.PostAsJsonAsync("/api/body-metrics", new { date = date ?? "2026-12-02", weightKg });

    [Fact]
    public async Task Targets_appear_once_profile_and_weight_are_known()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        Assert.Null((await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02")).Target);

        (await Weigh(80)).EnsureSuccessStatusCode();
        var wednesday = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-02");
        Assert.Equal((false, 2598), (wednesday.IsTrainingDay, wednesday.Target!.Kcal));
        var thursday = await GetAsync<DayTargetsResponse>("/api/targets?date=2026-12-03");
        Assert.Equal((true, 2948), (thursday.IsTrainingDay, thursday.Target!.Kcal));
    }

    [Fact]
    public async Task Profile_can_be_read_back()
    {
        (await Client.PutAsJsonAsync("/api/profile", Me)).EnsureSuccessStatusCode();
        var profile = await GetAsync<ProfileResponse>("/api/profile");
        Assert.Equal((Goal.Maintain, 4), (profile.Goal, profile.TrainingDays.Count));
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
    [InlineData("""{"sex":"Male","birthDate":"2001-12-02","heightCm":20,"activity":"Moderate","goal":"Cut","trainingDays":[]}""")]
    [InlineData("""{"sex":"Male","birthDate":"2025-12-02","heightCm":180,"activity":"Moderate","goal":"Cut","trainingDays":[]}""")]
    public async Task Impossible_profile_is_explained(string json) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PutAsync("/api/profile",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"))).StatusCode);

    [Fact]
    public async Task Impossible_weight_is_explained() => Assert.Equal(HttpStatusCode.BadRequest, (await Weigh(0)).StatusCode);
}
