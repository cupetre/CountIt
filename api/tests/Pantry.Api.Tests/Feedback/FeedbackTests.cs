using System.Net;
using System.Net.Http.Json;
using Pantry.Api.Feedback;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Feedback;

public class FeedbackTests : AppTest
{
    [Fact]
    public async Task Testers_send_feedback_and_the_owner_reads_it_with_who_sent_it()
    {
        var ana = await InviteAsync("ana@example.com");
        var sent = await ana.PostAsJsonAsync("/api/feedback", new { kind = "Bug", text = "  The scan button froze.  ", page = "/scan" });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        (await ana.PostAsJsonAsync("/api/feedback", new { kind = "Idea", text = "Dark mode please" })).EnsureSuccessStatusCode();

        var list = await GetAsync<List<FeedbackResponse>>("/api/feedback");
        Assert.Equal(["Dark mode please", "The scan button froze."], list.Select(f => f.Text)); // newest first
        var bug = list[1];
        Assert.Equal((FeedbackKind.Bug, "ana@example.com", "/scan", false), (bug.Kind, bug.From, bug.Page, bug.Done));
        Assert.Equal(Clock.UtcNow, bug.SentAt);
    }

    [Fact]
    public async Task Only_the_owner_sees_and_closes_feedback()
    {
        var ana = await InviteAsync("ana@example.com");
        (await ana.PostAsJsonAsync("/api/feedback", new { kind = "Other", text = "Hello" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/feedback")).StatusCode);

        var item = Assert.Single(await GetAsync<List<FeedbackResponse>>("/api/feedback"));
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PatchAsJsonAsync($"/api/feedback/{item.Id}", new { done = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PatchAsJsonAsync($"/api/feedback/{item.Id}", new { done = true })).StatusCode);

        Assert.True(Assert.Single(await GetAsync<List<FeedbackResponse>>("/api/feedback")).Done);
        Assert.Empty(await GetAsync<List<FeedbackResponse>>("/api/feedback?open=true"));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.PatchAsJsonAsync($"/api/feedback/{Guid.NewGuid()}", new { done = true })).StatusCode);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Empty_feedback_is_explained(string? text) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/feedback", new { kind = "Bug", text })).StatusCode);

    [Fact]
    public async Task Very_long_feedback_is_explained() =>
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PostAsJsonAsync("/api/feedback", new { kind = "Idea", text = new string('a', 4001) })).StatusCode);

    [Fact]
    public async Task Signed_out_people_cannot_send_feedback() =>
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await CreateClient().PostAsJsonAsync("/api/feedback", new { kind = "Bug", text = "x" })).StatusCode);
}
