using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Claude;

public class ClaudeClientTests
{
    private static readonly JsonObject Schema = new() { ["type"] = "object" };

    private static string Reply(string text, string stopReason = "end_turn") => JsonSerializer.Serialize(new
    {
        stop_reason = stopReason,
        content = new object[] { new { type = "thinking", thinking = "" }, new { type = "text", text } },
    });

    private static Task<JsonElement> Extract(StubHttpHandler handler, params ClaudeContent[] content) =>
        new ClaudeClient(
                new HttpClient(handler) { BaseAddress = new Uri("https://claude.test") },
                Options.Create(new ClaudeOptions { ApiKey = "key", RetryDelaysSeconds = [0, 0] }))
            .ExtractAsync("claude-sonnet-5-5", "Read it.", content, Schema, default);

    [Fact]
    public async Task Client_asks_for_schema_and_sends_version_header()
    {
        var stub = StubHttpHandler.FromJson(Reply("""{"ok":true}"""));
        var result = await Extract(stub, new ClaudeContent.Image([1, 2], "image/jpeg"), new ClaudeContent.Pdf([3]));

        Assert.True(result.GetProperty("ok").GetBoolean());
        Assert.Equal("2023-06-01", stub.Requests[0].Headers.GetValues("anthropic-version").Single());
        Assert.Equal("key", stub.Requests[0].Headers.GetValues("x-api-key").Single());

        var body = JsonDocument.Parse(stub.Bodies[0]).RootElement;
        Assert.Equal("json_schema", body.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        // claude-sonnet-5-5 answers 400 to forced tool use, so none may be sent.
        Assert.False(body.TryGetProperty("tool_choice", out _));
        var blocks = body.GetProperty("messages")[0].GetProperty("content");
        Assert.Equal("image", blocks[0].GetProperty("type").GetString());
        Assert.Equal("AQI=", blocks[0].GetProperty("source").GetProperty("data").GetString());
        Assert.Equal("document", blocks[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Without_a_key_it_says_so_and_never_invents_an_answer()
    {
        var stub = StubHttpHandler.FromJson("{}");
        var client = new ClaudeClient(new HttpClient(stub), Options.Create(new ClaudeOptions()));
        var e = await Assert.ThrowsAsync<ClaudeRequestException>(() => client.ExtractAsync("m", "", [], Schema, default));
        Assert.Contains("API key", e.Message);
        Assert.Empty(stub.Requests);
    }

    [Fact]
    public async Task Client_throws_unavailable_after_retries_on_529()
    {
        var stub = StubHttpHandler.FromJson("{}", (HttpStatusCode)529);
        await Assert.ThrowsAsync<ClaudeUnavailableException>(() => Extract(stub));
        Assert.Equal(3, stub.Requests.Count);
    }

    [Fact]
    public async Task Client_recovers_when_a_retry_succeeds()
    {
        var calls = 0;
        var stub = new StubHttpHandler(_ => ++calls == 1
            ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            : new HttpResponseMessage { Content = new StringContent(Reply("{}"), Encoding.UTF8, "application/json") });
        await Extract(stub);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData("max_tokens")]
    [InlineData("refusal")]
    public async Task Cut_off_or_refused_answer_is_an_error(string stopReason) =>
        await Assert.ThrowsAsync<JsonException>(() => Extract(StubHttpHandler.FromJson(Reply("{}", stopReason))));
}
