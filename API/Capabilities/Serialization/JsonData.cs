using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// An immutable, read-only representation of a JSON (or YAML) value tree,
/// allowing untyped inspection without exposing <c>System.Text.Json</c> types.
/// </summary>
/// <remarks>
/// Indexers return <c>null</c> when a key is missing, an index is out of range,
/// or the node is of another kind, enabling concise null-conditional navigation
/// such as <c>data["user"]?["name"]?.AsString()</c>. Pass any node to
/// <see cref="IJsonSerializer.Deserialize{T}(JsonData, JsonOptions?)"/> to bind
/// a subtree to a strongly typed lambda record or class.
/// </remarks>
public sealed class JsonData
{
    private static readonly IReadOnlyDictionary<string, JsonData> EmptyProperties = new Dictionary<string, JsonData>(StringComparer.Ordinal);

    private static readonly IReadOnlyList<JsonData> EmptyItems = Array.Empty<JsonData>();

    private readonly bool? _boolean;

    private readonly string? _text;

    private readonly string? _raw;

    /// <summary>The singleton JSON <c>null</c> value.</summary>
    public static JsonData Null { get; } = new(JsonDataKind.Null, null, null, "null", EmptyItems, EmptyProperties);

    #region Get-/Setters

    /// <summary>The kind of value represented by this node.</summary>
    public JsonDataKind Kind { get; }

    /// <summary>Whether this node represents JSON <c>null</c>.</summary>
    public bool IsNull => Kind == JsonDataKind.Null;

    /// <summary>Whether this node represents a JSON object.</summary>
    public bool IsObject => Kind == JsonDataKind.Object;

    /// <summary>Whether this node represents a JSON array.</summary>
    public bool IsArray => Kind == JsonDataKind.Array;

    /// <summary>The properties of an object node, or an empty dictionary for other kinds.</summary>
    public IReadOnlyDictionary<string, JsonData> Properties { get; }

    /// <summary>The elements of an array node, or an empty list for other kinds.</summary>
    public IReadOnlyList<JsonData> Items { get; }

    /// <summary>Number of properties for an object, items for an array, or <c>0</c> for scalars.</summary>
    public int Count => Kind switch
    {
        JsonDataKind.Object => Properties.Count,
        JsonDataKind.Array => Items.Count,
        _ => 0
    };

    /// <summary>Canonical JSON representation of this value.</summary>
    public string RawJson => _raw ?? FormatJson();

    /// <summary>Returns the child property value if this node is an object containing <paramref name="property"/>, otherwise <c>null</c>.</summary>
    public JsonData? this[string property]
        => Kind == JsonDataKind.Object && property != null && Properties.TryGetValue(property, out var value) ? value : null;

    /// <summary>Returns the element at <paramref name="index"/> if this node is an array and in range, otherwise <c>null</c>.</summary>
    public JsonData? this[int index]
        => Kind == JsonDataKind.Array && index >= 0 && index < Items.Count ? Items[index] : null;

    #endregion

    #region Initialization

    private JsonData(JsonDataKind kind, bool? boolean, string? text, string? raw, IReadOnlyList<JsonData> items,
                     IReadOnlyDictionary<string, JsonData> properties)
    {
        Kind = kind;
        _boolean = boolean;
        _text = text;
        _raw = raw;
        Items = items;
        Properties = properties;
    }

    /// <summary>Creates a boolean <see cref="JsonData"/> node.</summary>
    public static JsonData FromBoolean(bool value)
        => new(JsonDataKind.Boolean, value, null, value ? "true" : "false", EmptyItems, EmptyProperties);

    /// <summary>Creates a numeric <see cref="JsonData"/> node from an integer.</summary>
    public static JsonData FromNumber(long value)
    {
        var raw = value.ToString(CultureInfo.InvariantCulture);

        return new(JsonDataKind.Number, null, raw, raw, EmptyItems, EmptyProperties);
    }

    /// <summary>Creates a numeric <see cref="JsonData"/> node from a floating-point number.</summary>
    public static JsonData FromNumber(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "JSON numbers must be finite.");
        }

        var raw = value.ToString("R", CultureInfo.InvariantCulture);

        return new(JsonDataKind.Number, null, raw, raw, EmptyItems, EmptyProperties);
    }

    /// <summary>Creates a numeric <see cref="JsonData"/> node from a decimal.</summary>
    public static JsonData FromNumber(decimal value)
    {
        var raw = value.ToString(CultureInfo.InvariantCulture);

        return new(JsonDataKind.Number, null, raw, raw, EmptyItems, EmptyProperties);
    }

    /// <summary>Creates a numeric <see cref="JsonData"/> node from a validated raw JSON number literal.</summary>
    public static JsonData FromNumberRaw(string rawNumber)
    {
        if (string.IsNullOrWhiteSpace(rawNumber))
        {
            throw new ArgumentException("A JSON number literal must not be empty.", nameof(rawNumber));
        }

        return new(JsonDataKind.Number, null, rawNumber, rawNumber, EmptyItems, EmptyProperties);
    }

    /// <summary>Creates a string <see cref="JsonData"/> node, or <see cref="Null"/> when <paramref name="value"/> is <c>null</c>.</summary>
    public static JsonData FromString(string? value)
        => value == null ? Null : new(JsonDataKind.String, null, value, null, EmptyItems, EmptyProperties);

    /// <summary>Creates an array <see cref="JsonData"/> node.</summary>
    public static JsonData FromArray(IEnumerable<JsonData> items)
    {
        if (items == null)
        {
            throw new ArgumentNullException(nameof(items));
        }

        var copy = items.Select(i => i ?? Null).ToArray();

        return new(JsonDataKind.Array, null, null, null, copy, EmptyProperties);
    }

    /// <summary>Creates an object <see cref="JsonData"/> node.</summary>
    public static JsonData FromObject(IEnumerable<KeyValuePair<string, JsonData>> properties)
    {
        if (properties == null)
        {
            throw new ArgumentNullException(nameof(properties));
        }

        var copy = new Dictionary<string, JsonData>(StringComparer.Ordinal);

        foreach (var entry in properties)
        {
            copy[entry.Key] = entry.Value ?? Null;
        }

        return new(JsonDataKind.Object, null, null, null, EmptyItems, copy);
    }

    #endregion

    #region Functionality

    /// <summary>Looks up a property on an object node.</summary>
    public bool TryGetProperty(string name, out JsonData? value)
    {
        if (Kind == JsonDataKind.Object && name != null && Properties.TryGetValue(name, out var found))
        {
            value = found;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>Looks up a property on an object node, optionally matching case-insensitively.</summary>
    public JsonData? Get(string name, bool ignoreCase = false)
    {
        if (Kind != JsonDataKind.Object || name == null)
        {
            return null;
        }

        if (Properties.TryGetValue(name, out var exact))
        {
            return exact;
        }

        if (!ignoreCase)
        {
            return null;
        }

        foreach (var pair in Properties)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }

    /// <summary>Returns the string value if <see cref="Kind"/> is <see cref="JsonDataKind.String"/>, otherwise <c>null</c>.</summary>
    public string? AsString() => Kind == JsonDataKind.String ? _text : null;

    /// <summary>Returns the boolean value if <see cref="Kind"/> is <see cref="JsonDataKind.Boolean"/>, otherwise <c>null</c>.</summary>
    public bool? AsBoolean() => Kind == JsonDataKind.Boolean ? _boolean : null;

    /// <summary>Returns the 32-bit integer value if <see cref="Kind"/> is <see cref="JsonDataKind.Number"/> and fits, otherwise <c>null</c>.</summary>
    public int? AsInt32()
        => Kind == JsonDataKind.Number && int.TryParse(_text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Returns the 64-bit integer value if <see cref="Kind"/> is <see cref="JsonDataKind.Number"/> and fits, otherwise <c>null</c>.</summary>
    public long? AsInt64()
        => Kind == JsonDataKind.Number && long.TryParse(_text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Returns the double-precision value if <see cref="Kind"/> is <see cref="JsonDataKind.Number"/>, otherwise <c>null</c>.</summary>
    public double? AsDouble()
        => Kind == JsonDataKind.Number && double.TryParse(_text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Returns the decimal value if <see cref="Kind"/> is <see cref="JsonDataKind.Number"/> and fits, otherwise <c>null</c>.</summary>
    public decimal? AsDecimal()
        => Kind == JsonDataKind.Number && decimal.TryParse(_text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Parses a string value as a <see cref="DateTime"/> (round-trip ISO-8601), or <c>null</c>.</summary>
    public DateTime? AsDateTime()
        => Kind == JsonDataKind.String && DateTime.TryParse(_text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value) ? value : null;

    /// <summary>Parses a string value as a <see cref="DateTimeOffset"/> (round-trip ISO-8601), or <c>null</c>.</summary>
    public DateTimeOffset? AsDateTimeOffset()
        => Kind == JsonDataKind.String && DateTimeOffset.TryParse(_text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value) ? value : null;

    /// <summary>Parses a string value as a <see cref="Guid"/>, or <c>null</c>.</summary>
    public Guid? AsGuid()
        => Kind == JsonDataKind.String && Guid.TryParse(_text, out var value) ? value : null;

    /// <summary>Returns <see cref="RawJson"/>.</summary>
    public override string ToString() => RawJson;

    #endregion

    #region Formatting

    private string FormatJson()
    {
        var builder = new StringBuilder();
        AppendTo(builder);
        return builder.ToString();
    }

    private void AppendTo(StringBuilder builder)
    {
        switch (Kind)
        {
            case JsonDataKind.Null:
                builder.Append("null");
                break;

            case JsonDataKind.Boolean:
                builder.Append(_boolean == true ? "true" : "false");
                break;

            case JsonDataKind.Number:
                builder.Append(_text);
                break;

            case JsonDataKind.String:
                builder.Append('"').Append(JsonEncodedText.Encode(_text ?? string.Empty).ToString()).Append('"');
                break;

            case JsonDataKind.Array:
                builder.Append('[');

                for (var i = 0; i < Items.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    Items[i].AppendTo(builder);
                }

                builder.Append(']');
                break;

            case JsonDataKind.Object:
                builder.Append('{');

                var first = true;

                foreach (var pair in Properties)
                {
                    if (!first)
                    {
                        builder.Append(',');
                    }

                    first = false;

                    builder.Append('"').Append(JsonEncodedText.Encode(pair.Key).ToString()).Append("\":");
                    pair.Value.AppendTo(builder);
                }

                builder.Append('}');
                break;
        }
    }

    #endregion

}
