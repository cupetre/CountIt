using System.Text.Json.Nodes;

namespace Pantry.Api.Claude;

/// <summary>Small helpers to describe the answer Claude must give.</summary>
public static class JsonSchema
{
    public static JsonObject Type(string type) => new() { ["type"] = type };

    public static JsonObject Enum(params string[] values) => new()
    {
        ["type"] = "string", ["enum"] = new JsonArray([.. values.Select(v => JsonValue.Create(v))]),
    };

    public static JsonObject Nullable(JsonObject schema) => new() { ["anyOf"] = new JsonArray(schema, Type("null")) };

    public static JsonObject List(JsonObject items) => new() { ["type"] = "array", ["items"] = items };

    public static JsonObject Object(JsonObject properties) => new()
    {
        ["type"] = "object",
        ["required"] = new JsonArray([.. properties.Select(p => JsonValue.Create(p.Key))]),
        ["properties"] = properties,
        ["additionalProperties"] = false,
    };
}
