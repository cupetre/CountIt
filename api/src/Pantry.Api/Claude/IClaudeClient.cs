using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pantry.Api.Claude;

public abstract record ClaudeContent
{
    public sealed record Text(string Value) : ClaudeContent;
    public sealed record Image(byte[] Data, string MediaType) : ClaudeContent;
    public sealed record Pdf(byte[] Data) : ClaudeContent;
}

public interface IClaudeClient
{
    /// <summary>Sends the content and returns an answer that follows the JSON schema.</summary>
    Task<JsonElement> ExtractAsync(
        string model, string system, IReadOnlyList<ClaudeContent> content, JsonObject schema, CancellationToken ct);
}

/// <summary>Claude is overloaded or unreachable. Trying again later can work.</summary>
public class ClaudeUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Claude refused the request itself, for example because of a wrong API key.</summary>
public class ClaudeRequestException(string message) : Exception(message);
