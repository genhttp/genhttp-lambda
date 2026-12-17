using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Hardened YAML serialization, deserialization and read-only tree parsing,
/// reached as <c>Serializer.Yaml</c>.
/// </summary>
/// <remarks>
/// Uses public constructors and public properties only, with no custom type
/// resolvers and bounded recursion depth, payload size and alias expansion.
/// Typed deserialization requires a public parameterless constructor and public
/// read/write properties.
/// </remarks>
public interface IYamlSerializer
{

    /// <summary>Serializes <paramref name="value"/> to a YAML string.</summary>
    string Serialize<T>(T value, YamlOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> to UTF-8 YAML bytes.</summary>
    byte[] SerializeBytes<T>(T value, YamlOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> as UTF-8 YAML into <paramref name="target"/>.</summary>
    ValueTask SerializeAsync<T>(Stream target, T value, YamlOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Deserializes a YAML string into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(string yaml, YamlOptions? options = null);

    /// <summary>Deserializes UTF-8 YAML bytes into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(ReadOnlySpan<byte> yaml, YamlOptions? options = null);

    /// <summary>Deserializes UTF-8 YAML from <paramref name="yaml"/> into <typeparamref name="T"/>.</summary>
    ValueTask<T?> DeserializeAsync<T>(Stream yaml, YamlOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Parses a YAML string into a read-only <see cref="JsonData"/> tree.</summary>
    JsonData Parse(string yaml, YamlOptions? options = null);

    /// <summary>Parses UTF-8 YAML bytes into a read-only <see cref="JsonData"/> tree.</summary>
    JsonData Parse(ReadOnlySpan<byte> yaml, YamlOptions? options = null);

    /// <summary>Parses UTF-8 YAML from <paramref name="yaml"/> into a read-only <see cref="JsonData"/> tree.</summary>
    ValueTask<JsonData> ParseAsync(Stream yaml, YamlOptions? options = null, CancellationToken cancellation = default);

}
