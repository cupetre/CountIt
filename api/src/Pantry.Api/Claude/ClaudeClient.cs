using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace Pantry.Api.Claude;

public class ClaudeClient(HttpClient http, IOptions<ClaudeOptions> options) : IClaudeClient
{
    public async Task<JsonElement> ExtractAsync(
        string model, string system, IReadOnlyList<ClaudeContent> content, JsonObject schema, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(options.Value.ApiKey))
            throw new ClaudeRequestException(
                "This picture can't be read without an Anthropic API key. Add a key (the README shows how), or type it in yourself.");

        // Structured output rather than forced tool use, which current models reject.
        var body = new JsonObject
        {
            ["model"] = model,
            ["max_tokens"] = 32000,
            ["system"] = system,
            ["messages"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray([.. content.Select(Block)]),
            }),
            ["output_config"] = new JsonObject
            {
                ["effort"] = "medium",
                ["format"] = new JsonObject { ["type"] = "json_schema", ["schema"] = schema.DeepClone() },
            },
        };

        var reply = await SendAsync(body, ct);
        var stopReason = reply.GetProperty("stop_reason").GetString();
        if (stopReason != "end_turn") throw new JsonException($"Claude stopped early: {stopReason}");

        var text = reply.GetProperty("content").EnumerateArray()
            .First(b => b.GetProperty("type").GetString() == "text").GetProperty("text").GetString()!;
        return JsonDocument.Parse(text).RootElement;
    }

    private async Task<JsonElement> SendAsync(JsonObject body, CancellationToken ct)
    {
        var delays = options.Value.RetryDelaysSeconds;
        for (var attempt = 0; ; attempt++)
        {
            Exception failure;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/messages") { Content = JsonContent.Create(body) };
                request.Headers.Add("x-api-key", options.Value.ApiKey);
                request.Headers.Add("anthropic-version", "2023-06-01");
                using var response = await http.SendAsync(request, ct);

                if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                var status = (int)response.StatusCode;
                if (status != 429 && status < 500)
                    throw new ClaudeRequestException($"Claude rejected the request ({status}): {await ErrorText(response, ct)}");
                failure = new HttpRequestException($"Claude answered {status}");
            }
            catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
            {
                failure = e;
            }

            if (attempt >= delays.Length) throw new ClaudeUnavailableException("Claude is unavailable", failure);
            await Task.Delay(TimeSpan.FromSeconds(delays[attempt]), ct);
        }
    }

    private static async Task<string> ErrorText(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        try
        {
            return JsonNode.Parse(text)?["error"]?["message"]?.ToString() ?? "unknown error";
        }
        catch (JsonException)
        {
            return "unknown error";
        }
    }

    private static JsonNode Block(ClaudeContent content) => content switch
    {
        ClaudeContent.Text t => new JsonObject { ["type"] = "text", ["text"] = t.Value },
        ClaudeContent.Image i => Media("image", i.MediaType, i.Data),
        ClaudeContent.Pdf p => Media("document", "application/pdf", p.Data),
        _ => throw new ArgumentOutOfRangeException(nameof(content)),
    };

    private static JsonObject Media(string type, string mediaType, byte[] data) => new()
    {
        ["type"] = type,
        ["source"] = new JsonObject
        {
            ["type"] = "base64", ["media_type"] = mediaType, ["data"] = Convert.ToBase64String(data),
        },
    };
}
