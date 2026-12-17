using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Hardened binary Protocol Buffers serialization and deserialization,
/// reached as <c>Serializer.Protobuf</c>.
/// </summary>
/// <remarks>
/// Uses an isolated model per lambda rather than process-global state, with no
/// polymorphic <c>DynamicType</c>, no skipped constructors and no non-public
/// fields. Types require a public parameterless constructor and public
/// read/write properties. Mark properties with <see cref="SerializedOrderAttribute"/>
/// for stable field numbers across versions, or omit it for deterministic
/// ordinal ordering.
/// </remarks>
public interface IProtobufSerializer
{

    /// <summary>Serializes <paramref name="value"/> to Protocol Buffers bytes.</summary>
    byte[] Serialize<T>(T value);

    /// <summary>Serializes <paramref name="value"/> in Protocol Buffers format into <paramref name="target"/>.</summary>
    ValueTask SerializeAsync<T>(Stream target, T value, CancellationToken cancellation = default);

    /// <summary>Deserializes Protocol Buffers bytes into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(ReadOnlySpan<byte> data);

    /// <summary>Deserializes a Protocol Buffers byte array into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(byte[] data);

    /// <summary>Deserializes Protocol Buffers bytes from <paramref name="data"/> into <typeparamref name="T"/>.</summary>
    ValueTask<T?> DeserializeAsync<T>(Stream data, CancellationToken cancellation = default);

}
