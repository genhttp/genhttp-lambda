using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Capabilities;

/// <summary>
/// Generates JSON Schemas and deserializes structured outputs for typed
/// <c>ILambdaAgent.AskAsync&lt;T&gt;</c> / <c>RunAsync&lt;T&gt;</c> calls without requiring
/// reflection or <c>[JsonSerializable]</c> attributes in lambda code.
/// </summary>
internal static class AgentTaskSchema
{

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSchemaExporterOptions ExporterOptions = new()
    {
        TreatNullObliviousAsNonNullable = true
    };

    /// <summary>
    /// Attempts to generate a JSON Schema string describing <typeparamref name="T"/>.
    /// </summary>
    public static bool TryGenerate<T>(out string? schema, out string? error)
    {
        try
        {
            var node = JsonOptions.GetJsonSchemaAsNode(typeof(T), ExporterOptions);

            schema = node.ToJsonString();
            error = null;
            return true;
        }
        catch (Exception)
        {
            schema = null;
            error = $"Could not generate a JSON schema for type '{typeof(T).Name}'. Use a plain record or DTO with JSON-serializable properties.";
            return false;
        }
    }

    /// <summary>
    /// Validates that a caller-supplied schema string is valid JSON representing an object schema.
    /// </summary>
    public static bool IsValidJsonSchema(string schema)
    {
        try
        {
            using var doc = JsonDocument.Parse(schema);
            return doc.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to deserialize a structured <see cref="JsonData"/> value into <typeparamref name="T"/>
    /// using case-insensitive matching consistent with platform defaults.
    /// </summary>
    public static bool TryDeserialize<T>(JsonData data, out T? value)
    {
        try
        {
            using var doc = JsonDocument.Parse(data.RawJson);
            var element = doc.RootElement;

            var parsed = element.Deserialize<T>(JsonOptions);

            if (parsed is null)
            {
                value = default;
                return false;
            }

            // Ensure required non-nullable constructor/property values were not silently omitted when T is a record/class.
            if (element.ValueKind == JsonValueKind.Object && !MatchesGeneratedRequired<T>(element))
            {
                value = default;
                return false;
            }

            value = parsed;
            return true;
        }
        catch (Exception)
        {
            value = default;
            return false;
        }
    }

    /// <summary>
    /// Checks required properties derived from the generated schema for <typeparamref name="T"/>
    /// so missing fields fail cleanly rather than deserializing as defaults.
    /// </summary>
    private static bool MatchesGeneratedRequired<T>(JsonElement element)
    {
        try
        {
            var schema = JsonOptions.GetJsonSchemaAsNode(typeof(T), ExporterOptions);

            if (schema is not JsonObject obj || obj["required"] is not JsonArray required || required.Count == 0)
            {
                return true;
            }

            var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var prop in element.EnumerateObject())
            {
                present.Add(prop.Name);
            }

            foreach (var req in required)
            {
                if (req is JsonValue val && val.TryGetValue<string>(out var name) && !present.Contains(name))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception)
        {
            return true;
        }
    }

}
