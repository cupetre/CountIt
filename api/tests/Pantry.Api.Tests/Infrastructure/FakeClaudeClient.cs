using System.Text.Json;
using System.Text.Json.Nodes;
using Pantry.Api.Claude;

namespace Pantry.Api.Tests.Infrastructure;

/// <summary>Returns canned JSON, or throws when <see cref="Error"/> is set.</summary>
public class FakeClaudeClient : IClaudeClient
{
    public string Json { get; set; } = Fixture.Read("claude-receipt-lidl.json");
    public Exception? Error { get; set; }

    public Task<JsonElement> ExtractAsync(
        string model, string system, IReadOnlyList<ClaudeContent> content, JsonObject schema, CancellationToken ct) =>
        Error is null ? Task.FromResult(JsonDocument.Parse(Json).RootElement) : Task.FromException<JsonElement>(Error);
}
