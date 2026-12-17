using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Hardened JSON serialization, deserialization and read-only tree parsing,
/// reached as <c>Serializer.Json</c>.
/// </summary>
/// <remarks>
/// Defaults to camelCase property naming and case-insensitive matching, matching
/// GenHTTP's web routes. Supports records, classes, structs, enums, collections
/// and <see cref="JsonData"/>. Customize property names or exclusions with
/// <see cref="SerializedNameAttribute"/> and <see cref="SerializedIgnoreAttribute"/>.
/// </remarks>
public interface IJsonSerializer
{

    /// <summary>Serializes <paramref name="value"/> to a JSON string.</summary>
    string Serialize<T>(T value, JsonOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> to UTF-8 JSON bytes.</summary>
    byte[] SerializeBytes<T>(T value, JsonOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> as UTF-8 JSON into <paramref name="target"/>.</summary>
    ValueTask SerializeAsync<T>(Stream target, T value, JsonOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Deserializes a JSON string into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(string json, JsonOptions? options = null);

    /// <summary>Deserializes UTF-8 JSON bytes into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(ReadOnlySpan<byte> utf8Json, JsonOptions? options = null);

    /// <summary>Deserializes a parsed <see cref="JsonData"/> node into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(JsonData data, JsonOptions? options = null);

    /// <summary>Deserializes UTF-8 JSON from <paramref name="utf8Json"/> into <typeparamref name="T"/>.</summary>
    ValueTask<T?> DeserializeAsync<T>(Stream utf8Json, JsonOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Parses a JSON string into a read-only <see cref="JsonData"/> tree.</summary>
    JsonData Parse(string json, JsonOptions? options = null);

    /// <summary>Parses UTF-8 JSON bytes into a read-only <see cref="JsonData"/> tree.</summary>
    JsonData Parse(ReadOnlySpan<byte> utf8Json, JsonOptions? options = null);

    /// <summary>Parses UTF-8 JSON from <paramref name="utf8Json"/> into a read-only <see cref="JsonData"/> tree.</summary>
    ValueTask<JsonData> ParseAsync(Stream utf8Json, JsonOptions? options = null, CancellationToken cancellation = default);

}
