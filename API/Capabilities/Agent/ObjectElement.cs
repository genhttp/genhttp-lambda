using System.Text.Json;
using System.Text.Json.Serialization;

namespace GenHTTP.Lambda.Capabilities.Agent;

/// <summary>
/// A structured JSON object returned by the agent.
/// </summary>
/// <param name="Value">Parsed JSON element</param>
/// <param name="Name">Optional logical name for this object</param>
public sealed record ObjectElement(JsonElement Value, string? Name = null) : AgentElement
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Deserializes <see cref="Value"/> into <typeparamref name="T"/> using
    /// case-insensitive property matching matching platform defaults.
    /// </summary>
    public T? Read<T>() => Value.Deserialize<T>(JsonOptions);

}
