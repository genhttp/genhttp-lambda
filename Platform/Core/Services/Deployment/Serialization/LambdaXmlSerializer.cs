using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

using GenHTTP.Lambda.Capabilities.Serialization;

namespace GenHTTP.Lambda.Services.Deployment.Serialization;

/// <summary>
/// Hardened <see cref="IXmlSerializer"/> implementation: always prohibits
/// DTDs, sets <c>XmlResolver = null</c>, enforces bounded depth, node count
/// and payload size, and validates target types at runtime.
/// </summary>
internal sealed class LambdaXmlSerializer : IXmlSerializer
{
    private readonly SerializationTypeGuard _guard;

    private readonly ConcurrentDictionary<Type, XmlSerializer> _serializers = [];

    internal LambdaXmlSerializer(SerializationTypeGuard guard)
    {
        _guard = guard;
    }

    #region Functionality

    public string Serialize<T>(T value, XmlOptions? options = null)
    {
        _guard.EnsureSerializable(typeof(T), value);

        var settings = WriterSettings(options);

        using var buffer = new MemoryStream();

        using (var writer = XmlWriter.Create(buffer, settings))
        {
            SerializerFor(typeof(T)).Serialize(writer, value);
        }

        return SerializationBounds.Utf8NoBom.GetString(buffer.ToArray());
    }

    public byte[] SerializeBytes<T>(T value, XmlOptions? options = null)
    {
        _guard.EnsureSerializable(typeof(T), value);

        var settings = WriterSettings(options);

        using var buffer = new MemoryStream();

        using (var writer = XmlWriter.Create(buffer, settings))
        {
            SerializerFor(typeof(T)).Serialize(writer, value);
        }

        return buffer.ToArray();
    }

    public async ValueTask SerializeAsync<T>(Stream target, T value, XmlOptions? options = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        var bytes = SerializeBytes(value, options);

        await target.WriteAsync(bytes, cancellation);
    }

    public T? Deserialize<T>(string xml, XmlOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(xml, "XML");

        _guard.EnsureDeserializable(typeof(T));

        var maxDepth = SerializationBounds.ClampDepth((options ?? XmlOptions.Default).MaxDepth);

        using var stringReader = new StringReader(xml);
        using var inner = XmlReader.Create(stringReader, ReaderSettings());
        using var reader = new BoundedXmlReader(inner, maxDepth);

        return (T?)SerializerFor(typeof(T)).Deserialize(reader);
    }

    public T? Deserialize<T>(ReadOnlySpan<byte> xml, XmlOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(xml.Length, "XML");

        _guard.EnsureDeserializable(typeof(T));

        var maxDepth = SerializationBounds.ClampDepth((options ?? XmlOptions.Default).MaxDepth);

        using var stream = new MemoryStream(xml.ToArray(), writable: false);
        using var inner = XmlReader.Create(stream, ReaderSettings());
        using var reader = new BoundedXmlReader(inner, maxDepth);

        return (T?)SerializerFor(typeof(T)).Deserialize(reader);
    }

    public async ValueTask<T?> DeserializeAsync<T>(Stream xml, XmlOptions? options = null, CancellationToken cancellation = default)
    {
        _guard.EnsureDeserializable(typeof(T));

        var bytes = await SerializationBounds.ReadBoundedAsync(xml, "XML", cancellation);

        return Deserialize<T>(bytes.AsSpan(), options);
    }

    public XmlData Parse(string xml, XmlOptions? options = null)
    {
        SerializationBounds.EnsureTextSize(xml, "XML");

        var maxDepth = SerializationBounds.ClampDepth((options ?? XmlOptions.Default).MaxDepth);

        using var stringReader = new StringReader(xml);
        using var inner = XmlReader.Create(stringReader, ReaderSettings());
        using var reader = new BoundedXmlReader(inner, maxDepth);

        return ReadDocument(reader);
    }

    public XmlData Parse(ReadOnlySpan<byte> xml, XmlOptions? options = null)
    {
        SerializationBounds.EnsurePayloadSize(xml.Length, "XML");

        var maxDepth = SerializationBounds.ClampDepth((options ?? XmlOptions.Default).MaxDepth);

        using var stream = new MemoryStream(xml.ToArray(), writable: false);
        using var inner = XmlReader.Create(stream, ReaderSettings());
        using var reader = new BoundedXmlReader(inner, maxDepth);

        return ReadDocument(reader);
    }

    public async ValueTask<XmlData> ParseAsync(Stream xml, XmlOptions? options = null, CancellationToken cancellation = default)
    {
        var bytes = await SerializationBounds.ReadBoundedAsync(xml, "XML", cancellation);

        return Parse(bytes.AsSpan(), options);
    }

    public string Format(XmlData root, XmlOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);

        var maxDepth = SerializationBounds.ClampDepth((options ?? XmlOptions.Default).MaxDepth);

        using var buffer = new MemoryStream();

        using (var writer = XmlWriter.Create(buffer, WriterSettings(options)))
        {
            WriteElement(writer, root, 0, maxDepth);
        }

        return SerializationBounds.Utf8NoBom.GetString(buffer.ToArray());
    }

    #endregion

    #region Helpers

    private XmlSerializer SerializerFor(Type type) => _serializers.GetOrAdd(type, BuildSerializer);

    private XmlSerializer BuildSerializer(Type root)
    {
        var overrides = BuildOverrides(root);

        return overrides != null ? new XmlSerializer(root, overrides) : new XmlSerializer(root);
    }

    private XmlAttributeOverrides? BuildOverrides(Type root)
    {
        XmlAttributeOverrides? overrides = null;

        var seen = new HashSet<Type>();
        var queue = new Queue<Type>();

        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var type = queue.Dequeue();

            if (!seen.Add(type))
            {
                continue;
            }

            if (type.IsArray)
            {
                queue.Enqueue(type.GetElementType()!);
                continue;
            }

            if (type.IsGenericType)
            {
                foreach (var arg in type.GetGenericArguments())
                {
                    queue.Enqueue(arg);
                }
            }

            if (!_guard.IsLambdaType(type))
            {
                continue;
            }

            if (type.GetCustomAttribute<SerializedNameAttribute>() is { } typeName)
            {
                overrides ??= new XmlAttributeOverrides();
                overrides.Add(type, new XmlAttributes { XmlRoot = new XmlRootAttribute(typeName.Name) });
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                if (property.IsDefined(typeof(SerializedIgnoreAttribute), inherit: true))
                {
                    overrides ??= new XmlAttributeOverrides();
                    overrides.Add(type, property.Name, new XmlAttributes { XmlIgnore = true });
                    continue;
                }

                if (property.GetCustomAttribute<SerializedNameAttribute>() is { } propName)
                {
                    overrides ??= new XmlAttributeOverrides();
                    var attrs = new XmlAttributes();
                    attrs.XmlElements.Add(new XmlElementAttribute(propName.Name));
                    overrides.Add(type, property.Name, attrs);
                }

                queue.Enqueue(property.PropertyType);
            }
        }

        return overrides;
    }

    private static XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        MaxCharactersInDocument = SerializationBounds.MaxPayloadBytes,
        MaxCharactersFromEntities = 0
    };

    private static XmlWriterSettings WriterSettings(XmlOptions? options)
    {
        var effective = options ?? XmlOptions.Default;

        return new XmlWriterSettings
        {
            Indent = effective.Indented,
            OmitXmlDeclaration = effective.OmitDeclaration,
            Encoding = SerializationBounds.Utf8NoBom
        };
    }

    private static XmlData ReadDocument(XmlReader reader)
    {
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            throw new InvalidOperationException("The XML document does not contain a root element.");
        }

        return ReadElement(reader);
    }

    private static XmlData ReadElement(XmlReader reader)
    {
        var name = reader.LocalName;
        var ns = string.IsNullOrEmpty(reader.NamespaceURI) ? null : reader.NamespaceURI;

        Dictionary<string, string>? attributes = null;

        if (reader.HasAttributes)
        {
            attributes = new Dictionary<string, string>(StringComparer.Ordinal);

            while (reader.MoveToNextAttribute())
            {
                if (reader.Name == "xmlns" || reader.Prefix == "xmlns")
                {
                    continue;
                }

                attributes[reader.LocalName] = reader.Value;
            }

            reader.MoveToElement();
        }

        if (reader.IsEmptyElement)
        {
            reader.ReadStartElement();
            return new XmlData(name, null, attributes, null, ns);
        }

        var children = new List<XmlData>();
        StringBuilder? text = null;

        reader.ReadStartElement();

        while (reader.NodeType != XmlNodeType.EndElement && !reader.EOF)
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    children.Add(ReadElement(reader));
                    break;

                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    text ??= new StringBuilder();
                    text.Append(reader.Value);
                    reader.Read();
                    break;

                default:
                    reader.Read();
                    break;
            }
        }

        if (reader.NodeType == XmlNodeType.EndElement)
        {
            reader.ReadEndElement();
        }

        return new XmlData(name, text?.ToString(), attributes, children.Count > 0 ? children : null, ns);
    }

    private static void WriteElement(XmlWriter writer, XmlData element, int depth, int maxDepth)
    {
        if (depth >= maxDepth)
        {
            throw new InvalidOperationException($"The XML element tree exceeds the maximum allowed depth of {maxDepth}.");
        }

        if (element.Namespace != null)
        {
            writer.WriteStartElement(element.Name, element.Namespace);
        }
        else
        {
            writer.WriteStartElement(element.Name);
        }

        foreach (var (key, value) in element.Attributes)
        {
            writer.WriteAttributeString(key, value);
        }

        if (element.Value != null)
        {
            writer.WriteString(element.Value);
        }

        foreach (var child in element.Elements)
        {
            WriteElement(writer, child, depth + 1, maxDepth);
        }

        writer.WriteEndElement();
    }

    #endregion

}

/// <summary>
/// Wraps an <see cref="XmlReader"/> to enforce strict nesting depth and node
/// count bounds during both typed deserialization and DOM parsing.
/// </summary>
file sealed class BoundedXmlReader(XmlReader inner, int maxDepth) : XmlReader
{
    private int _nodes;

    public override bool Read()
    {
        if (!inner.Read())
        {
            return false;
        }

        if (inner.Depth > maxDepth)
        {
            throw new InvalidOperationException($"The XML document exceeds the maximum allowed depth of {maxDepth}.");
        }

        if (++_nodes > SerializationBounds.MaxNodes)
        {
            throw new InvalidOperationException($"The XML document exceeds the maximum allowed node count of {SerializationBounds.MaxNodes}.");
        }

        return true;
    }

    public override XmlNodeType NodeType => inner.NodeType;
    public override string LocalName => inner.LocalName;
    public override string NamespaceURI => inner.NamespaceURI;
    public override string Prefix => inner.Prefix;
    public override string Value => inner.Value;
    public override int Depth => inner.Depth;
    public override string BaseURI => string.Empty;
    public override bool IsEmptyElement => inner.IsEmptyElement;
    public override int AttributeCount => inner.AttributeCount;
    public override bool EOF => inner.EOF;
    public override ReadState ReadState => inner.ReadState;
    public override XmlNameTable NameTable => inner.NameTable;
    public override string? GetAttribute(string name) => inner.GetAttribute(name);
    public override string? GetAttribute(string name, string? namespaceURI) => inner.GetAttribute(name, namespaceURI);
    public override string GetAttribute(int i) => inner.GetAttribute(i);
    public override bool MoveToAttribute(string name) => inner.MoveToAttribute(name);
    public override bool MoveToAttribute(string name, string? ns) => inner.MoveToAttribute(name, ns);
    public override bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
    public override bool MoveToNextAttribute() => inner.MoveToNextAttribute();
    public override bool MoveToElement() => inner.MoveToElement();
    public override bool ReadAttributeValue() => inner.ReadAttributeValue();
    public override string? LookupNamespace(string prefix) => inner.LookupNamespace(prefix);
    public override void ResolveEntity() => throw new InvalidOperationException("XML entity resolution is disabled.");

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }

}
