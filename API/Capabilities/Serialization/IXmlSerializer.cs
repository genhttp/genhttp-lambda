using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GenHTTP.Lambda.Capabilities.Serialization;

/// <summary>
/// Hardened XML serialization, deserialization and safe element-tree parsing
/// and formatting, reached as <c>Serializer.Xml</c>.
/// </summary>
/// <remarks>
/// Always prohibits DTD processing and external entity or URI resolution
/// (<c>XmlResolver = null</c>) and enforces bounded document size and nesting
/// depth. Typed serialization requires a public parameterless constructor and
/// public read/write properties; use <see cref="Parse(string, XmlOptions?)"/>
/// and <see cref="Format"/> for arbitrary XML documents such as RSS, Atom,
/// Sitemaps or SVG.
/// </remarks>
public interface IXmlSerializer
{

    /// <summary>Serializes <paramref name="value"/> to an XML string.</summary>
    string Serialize<T>(T value, XmlOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> to UTF-8 XML bytes.</summary>
    byte[] SerializeBytes<T>(T value, XmlOptions? options = null);

    /// <summary>Serializes <paramref name="value"/> as UTF-8 XML into <paramref name="target"/>.</summary>
    ValueTask SerializeAsync<T>(Stream target, T value, XmlOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Deserializes an XML string into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(string xml, XmlOptions? options = null);

    /// <summary>Deserializes UTF-8 XML bytes into <typeparamref name="T"/>.</summary>
    T? Deserialize<T>(ReadOnlySpan<byte> xml, XmlOptions? options = null);

    /// <summary>Deserializes XML from <paramref name="xml"/> into <typeparamref name="T"/>.</summary>
    ValueTask<T?> DeserializeAsync<T>(Stream xml, XmlOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Parses an XML string into a safe, immutable <see cref="XmlData"/> element tree.</summary>
    XmlData Parse(string xml, XmlOptions? options = null);

    /// <summary>Parses UTF-8 XML bytes into a safe, immutable <see cref="XmlData"/> element tree.</summary>
    XmlData Parse(ReadOnlySpan<byte> xml, XmlOptions? options = null);

    /// <summary>Parses XML from <paramref name="xml"/> into a safe, immutable <see cref="XmlData"/> element tree.</summary>
    ValueTask<XmlData> ParseAsync(Stream xml, XmlOptions? options = null, CancellationToken cancellation = default);

    /// <summary>Formats an <see cref="XmlData"/> element tree as an XML string.</summary>
    string Format(XmlData root, XmlOptions? options = null);

}
