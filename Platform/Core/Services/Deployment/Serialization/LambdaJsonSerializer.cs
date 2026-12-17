using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Hardened <see cref="IJsonSerializer"/> implementation backed by
/// <c>System.Text.Json</c> with platform-owned options, bounded depth and
/// payload size, and runtime type validation.
/// </summary>
internal sealed class LambdaJsonSerializer : IJsonSerializer
{
    private readonly SerializationTypeGuard _guard;

    private readonly ConcurrentDictionary<JsonOptions, JsonSerializerOptions> _options = [];

    internal LambdaJsonSerializer(SerializationTypeGuard guard)
    {
        _guard = guard;
    }

    #region Functionality

    public string Serialize<T>(T value, JsonOptions? options = null)
    {
        _guard.EnsureSerializable(typeof(T), value);

        return JsonSerializer.Serialize(value, Resolve(options));
    }

    public byte[] SerializeBytes<T>(T value, JsonOptions? options = null)
    {
        _guard.EnsureSerializable(typeof(T), value);

        return JsonSerializer.SerializeToUtf8Bytes(value, Resolve(options));
    }

    public ValueTask SerializeAsync<T>(Stream target, T value, JsonOptions? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        _guard.EnsureSerializable(typeof(T), value);

        return new ValueTask(JsonSerializer.SerializeAsync(target, value, Resolve(options), cancellation));
    }

    public T? Deserialize<T>(string json, JsonOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(json, "JSON");

        _guard.EnsureDeserializable(typeof(T));

        return JsonSerializer.Deserialize<T>(json, Resolve(options));
    }

    public T? Deserialize<T>(ReadOnlySpan<byte> utf8Json, JsonOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(utf8Json.Length, "JSON");

        _guard.EnsureDeserializable(typeof(T));

        return JsonSerializer.Deserialize<T>(utf8Json, Resolve(options));
    }

    public T? Deserialize<T>(JsonData data, JsonOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);

        _guard.EnsureDeserializable(typeof(T));

        return JsonSerializer.Deserialize<T>(data.RawJson, Resolve(options));
    }

    public async ValueTask<T?> DeserializeAsync<T>(Stream utf8Json, JsonOptions? options = null, CancellationToken cancellation = default)
    {
        _guard.EnsureDeserializable(typeof(T));

        var bytes = await SerializationBounds.ReadBoundedAsync(utf8Json, "JSON", cancellation);

        return JsonSerializer.Deserialize<T>(bytes, Resolve(options));
    }

    public JsonData Parse(string json, JsonOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(json, "JSON");

        using var document = JsonDocument.Parse(json, DocumentOptions(options));

        return FromElement(document.RootElement);
    }

    public JsonData Parse(ReadOnlySpan<byte> utf8Json, JsonOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(utf8Json.Length, "JSON");

        using var document = JsonDocument.Parse(utf8Json.ToArray(), DocumentOptions(options));

        return FromElement(document.RootElement);
    }

    public async ValueTask<JsonData> ParseAsync(Stream utf8Json, JsonOptions? options = null, CancellationToken cancellation = default)
    {
        var bytes = await SerializationBounds.ReadBoundedAsync(utf8Json, "JSON", cancellation);

        using var document = JsonDocument.Parse(bytes, DocumentOptions(options));

        return FromElement(document.RootElement);
    }

    /// <summary>
    /// Parses a JSON string into an immutable <see cref="JsonData"/> tree with
    /// platform safety bounds (depth, payload size and node count).
    /// </summary>
    internal static JsonData ParseBounded(string json)
    {
        SerializationBounds.EnsureTextSize(json, "JSON");

        using var document = JsonDocument.Parse(json, DocumentOptions(null));

        return FromElement(document.RootElement);
    }

    #endregion

    #region Options & Conversion

    private JsonSerializerOptions Resolve(JsonOptions? requested)
    {
        var normalized = Normalize(requested);

        return _options.GetOrAdd(normalized, BuildOptions);
    }

    private static JsonOptions Normalize(JsonOptions? options)
    {
        var source = options ?? JsonOptions.Default;

        return source with { MaxDepth = SerializationBounds.ClampDepth(source.MaxDepth) };
    }

    private static JsonSerializerOptions BuildOptions(JsonOptions options)
    {
        var resolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers = { ApplyAttributes }
        };

        var result = new JsonSerializerOptions
        {
            PropertyNamingPolicy = options.CamelCase ? JsonNamingPolicy.CamelCase : null,
            WriteIndented = options.Indented,
            DefaultIgnoreCondition = options.IgnoreNulls ? JsonIgnoreCondition.WhenWritingNull : JsonIgnoreCondition.Never,
            PropertyNameCaseInsensitive = options.CaseInsensitive,
            AllowTrailingCommas = options.AllowTrailingCommas,
            ReadCommentHandling = options.AllowComments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow,
            MaxDepth = options.MaxDepth,
            IncludeFields = false,
            TypeInfoResolver = resolver
        };

        result.Converters.Add(new JsonDataConverter());

        if (options.EnumsAsStrings)
        {
            result.Converters.Add(new JsonStringEnumConverter());
        }

        return result;
    }

    private static JsonDocumentOptions DocumentOptions(JsonOptions? options)
    {
        var normalized = Normalize(options);

        return new JsonDocumentOptions
        {
            AllowTrailingCommas = normalized.AllowTrailingCommas,
            CommentHandling = normalized.AllowComments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow,
            MaxDepth = normalized.MaxDepth
        };
    }

    private static void ApplyAttributes(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }

        for (var i = typeInfo.Properties.Count - 1; i >= 0; i--)
        {
            var property = typeInfo.Properties[i];

            if (property.AttributeProvider is not ICustomAttributeProvider provider)
            {
                continue;
            }

            if (provider.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
            {
                if (property.AssociatedParameter != null)
                {
                    property.ShouldSerialize = static (_, _) => false;
                }
                else
                {
                    typeInfo.Properties.RemoveAt(i);
                }

                continue;
            }

            if (provider.GetCustomAttributes(typeof(SerializedNameAttribute), inherit: true).OfType<SerializedNameAttribute>().FirstOrDefault() is { } named)
            {
                property.Name = named.Name;
            }

            if (provider.GetCustomAttributes(typeof(SerializedOrderAttribute), inherit: true).OfType<SerializedOrderAttribute>().FirstOrDefault() is { } ordered)
            {
                property.Order = ordered.Order;
            }
        }
    }

    internal static JsonData FromElement(JsonElement element)
    {
        var nodes = 0;

        return Convert(element, ref nodes);

        static JsonData Convert(JsonElement current, ref int count)
        {
            if (++count > SerializationBounds.MaxNodes)
            {
                throw new InvalidOperationException($"The JSON document exceeds the maximum allowed node count of {SerializationBounds.MaxNodes}.");
            }

            return current.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => JsonData.Null,
                JsonValueKind.True => JsonData.FromBoolean(true),
                JsonValueKind.False => JsonData.FromBoolean(false),
                JsonValueKind.Number => JsonData.FromNumberRaw(current.GetRawText()),
                JsonValueKind.String => JsonData.FromString(current.GetString()),
                JsonValueKind.Array => ConvertArray(current, ref count),
                JsonValueKind.Object => ConvertObject(current, ref count),
                _ => JsonData.Null
            };
        }

        static JsonData ConvertArray(JsonElement array, ref int count)
        {
            var items = new List<JsonData>();

            foreach (var item in array.EnumerateArray())
            {
                items.Add(Convert(item, ref count));
            }

            return JsonData.FromArray(items);
        }

        static JsonData ConvertObject(JsonElement obj, ref int count)
        {
            var properties = new Dictionary<string, JsonData>(StringComparer.Ordinal);

            foreach (var prop in obj.EnumerateObject())
            {
                properties[prop.Name] = Convert(prop.Value, ref count);
            }

            return JsonData.FromObject(properties);
        }
    }

    #endregion

}

/// <summary>
/// Allows <see cref="JsonData"/> properties to serialize and deserialize
/// natively inside strongly typed lambda records and classes.
/// </summary>
file sealed class JsonDataConverter : JsonConverter<JsonData>
{

    public override JsonData Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);

        return LambdaJsonSerializer.FromElement(document.RootElement);
    }

    public override void Write(Utf8JsonWriter writer, JsonData value, JsonSerializerOptions options)
    {
        if (value == null || value.IsNull)
        {
            writer.WriteNullValue();
            return;
        }

        using var document = JsonDocument.Parse(value.RawJson);

        document.RootElement.WriteTo(writer);
    }

}
