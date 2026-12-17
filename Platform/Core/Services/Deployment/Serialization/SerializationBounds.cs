using System.Text;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Shared safety bounds enforced across all platform serialization formats:
/// payload byte limits, nesting depth bounds and node caps.
/// </summary>
internal static class SerializationBounds
{

    /// <summary>Maximum serialized payload accepted for reading or parsing (16 MB).</summary>
    internal const int MaxPayloadBytes = 16 * 1024 * 1024;

    /// <summary>Maximum nesting depth any option may request.</summary>
    internal const int MaxDepth = 64;

    /// <summary>Maximum number of DOM nodes produced when parsing untyped JSON, XML or YAML.</summary>
    internal const int MaxNodes = 100_000;

    /// <summary>UTF-8 encoding without a byte-order mark for text outputs.</summary>
    internal static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    #region Functionality

    internal static int ClampDepth(int requested) => Math.Clamp(requested, 1, MaxDepth);

    internal static void EnsurePayloadSize(int bytes, string format)
    {
        if (bytes > MaxPayloadBytes)
        {
            throw new InvalidOperationException($"The {format} payload exceeds the maximum allowed size of {MaxPayloadBytes} bytes.");
        }
    }

    internal static void EnsureTextSize(string text, string format)
    {
        ArgumentNullException.ThrowIfNull(text);

        if (Encoding.UTF8.GetByteCount(text) > MaxPayloadBytes)
        {
            throw new InvalidOperationException($"The {format} payload exceeds the maximum allowed size of {MaxPayloadBytes} bytes.");
        }
    }

    /// <summary>
    /// Reads a stream up to <see cref="MaxPayloadBytes"/> bytes, refusing
    /// payloads that exceed the limit without buffering unbounded input.
    /// </summary>
    internal static ValueTask<byte[]> ReadBoundedAsync(Stream stream, string format, CancellationToken cancellation)
    {
        ArgumentNullException.ThrowIfNull(stream);

        if (stream.CanSeek && stream.Length - stream.Position > MaxPayloadBytes)
        {
            throw new InvalidOperationException($"The {format} payload exceeds the maximum allowed size of {MaxPayloadBytes} bytes.");
        }

        return ReadChunksAsync(stream, format, cancellation);
    }

    private static async ValueTask<byte[]> ReadChunksAsync(Stream stream, string format, CancellationToken cancellation)
    {
        using var buffer = new MemoryStream();

        var chunk = new byte[16 * 1024];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellation);

            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > MaxPayloadBytes)
            {
                throw new InvalidOperationException($"The {format} payload exceeds the maximum allowed size of {MaxPayloadBytes} bytes.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    #endregion

}
