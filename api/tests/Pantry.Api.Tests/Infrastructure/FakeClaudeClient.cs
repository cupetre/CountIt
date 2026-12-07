using System.Text.Json;
using System.Text.Json.Nodes;
using Pantry.Api.Claude;

namespace Pantry.Api.Tests.Infrastructure;

/// <summary>Returns canned JSON, or throws when <see cref="Error"/> is set. Remembers what it was asked.</summary>
public class FakeClaudeClient : IClaudeClient
{
    public string Json { get; set; } = Fixture.Read("claude-receipt-lidl.json");
    public Exception? Error { get; set; }
    public string? LastModel { get; private set; }
    public IReadOnlyList<ClaudeContent> LastContent { get; private set; } = [];
    public int Calls => _calls;
    private int _calls;

    public Task<JsonElement> ExtractAsync(
        string model, string system, IReadOnlyList<ClaudeContent> content, JsonObject schema, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        (LastModel, LastContent) = (model, content);
        return Error is null ? Task.FromResult(JsonDocument.Parse(Json).RootElement) : Task.FromException<JsonElement>(Error);
    }
}
