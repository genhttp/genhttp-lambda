using System.Text.Json;
using System.Text.Json.Serialization;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// A structured JSON object returned by the agent.
/// </summary>
/// <param name="Value">Parsed JSON data tree</param>
/// <param name="Name">Optional logical name for this object</param>
public sealed record ObjectElement(JsonData Value, string? Name = null) : AgentElement
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        MaxDepth = 64,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Deserializes <see cref="Value"/> into <typeparamref name="T"/> using
    /// case-insensitive property matching matching platform defaults.
    /// </summary>
    public T? Read<T>() => JsonSerializer.Deserialize<T>(Value.RawJson, JsonOptions);

}
